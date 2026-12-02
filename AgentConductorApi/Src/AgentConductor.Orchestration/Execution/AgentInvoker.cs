using AgentConductor.Application.Responses;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AgentConductor.Orchestration.Execution;

/// <summary>
/// Single place where a <see cref="ChatCompletionAgent"/> is invoked: transient-error retry and
/// token accounting live here so no strategy duplicates them.
/// </summary>
public interface IAgentInvoker
{
    Task<AgentInvocationResult> InvokeAsync(ChatCompletionAgent agent, ChatHistory history, CancellationToken ct);
}

public sealed record AgentInvocationResult(
    List<ChatMessageContent> Messages,
    int InputTokens,
    int OutputTokens)
{
    /// <summary>All non-empty message contents joined with new lines.</summary>
    public string Text => string.Join("\n", Messages
        .Where(m => !string.IsNullOrWhiteSpace(m.Content))
        .Select(m => m.Content));
}

public sealed class AgentInvoker(ILogger<AgentInvoker> _logger) : IAgentInvoker
{
    private const int MaxRetries = 3;

    public async Task<AgentInvocationResult> InvokeAsync(ChatCompletionAgent agent, ChatHistory history, CancellationToken ct)
    {
        for (int attempt = 1; attempt <= MaxRetries; attempt++)
        {
            try
            {
                int historyBefore = history.Count;
                // Everything billed inside this invocation, including each tool-calling round-trip, is measured at the HTTP layer.
                using var usage = LlmCallCounter.Begin();
                var responses = new List<ChatMessageContent>();
                await foreach (ChatMessageContent message in agent.InvokeAsync(history, cancellationToken: ct))
                {
                    responses.Add(message);
                }

                if (usage.HttpCalls > 0)
                    return new AgentInvocationResult(responses, usage.HttpInputTokens, usage.HttpOutputTokens);

                // Fallback when the connector is not routed through the usage handler: read the usage metadata of the
                // yielded answer and of the tool-calling turns the agent appended to the caller's history.
                var billed = new List<ChatMessageContent>(history.Skip(historyBefore));
                foreach (ChatMessageContent response in responses)
                {
                    if (!billed.Any(m => ReferenceEquals(m, response))) billed.Add(response);
                }

                var (input, output) = ExtractTokenUsage(billed);
                usage.Dispose();
                LlmCallCounter.Record(CountLlmCalls(billed));
                return new AgentInvocationResult(responses, input, output);
            }
            catch (HttpOperationException ex) when (attempt < MaxRetries && IsTransient(ex))
            {
                int delay = attempt * 5;
                _logger.LogWarning("Agent '{AgentName}' got transient error (attempt {Attempt}/{Max}). Retrying in {Delay}s...",
                    agent.Name, attempt, MaxRetries, delay);
                await Task.Delay(TimeSpan.FromSeconds(delay), ct);
            }
        }

        throw new InvalidOperationException($"Agent '{agent.Name}' failed after {MaxRetries} retries.");
    }

    /// <summary>
    /// Each assistant message that carries usage metadata is one model round-trip (tool-calling turns yield several).
    /// An invocation always costs at least one call, so the count is a lower bound when a connector omits usage.
    /// </summary>
    public static int CountLlmCalls(IEnumerable<ChatMessageContent> responses) =>
        Math.Max(1, responses.Count(r => r.Metadata?.TryGetValue("Usage", out var usage) == true && usage is not null));

    private static bool IsTransient(HttpOperationException ex) =>
        ex.Message.Contains("503") || ex.Message.Contains("429") || ex.Message.Contains("Service Unavailable");

    /// <summary>
    /// Connector-specific usage objects differ by vendor; reading the two well-known properties
    /// reflectively keeps this vendor-agnostic.
    /// </summary>
    public static (int InputTokens, int OutputTokens) ExtractTokenUsage(IEnumerable<ChatMessageContent> responses)
    {
        int input = 0, output = 0;

        foreach (var response in responses)
        {
            if (response.Metadata?.TryGetValue("Usage", out var usageObj) != true || usageObj is null)
                continue;

            var usageType = usageObj.GetType();
            if (usageType.GetProperty("InputTokenCount")?.GetValue(usageObj) is int inp) input += inp;
            if (usageType.GetProperty("OutputTokenCount")?.GetValue(usageObj) is int outp) output += outp;
        }

        return (input, output);
    }
}
