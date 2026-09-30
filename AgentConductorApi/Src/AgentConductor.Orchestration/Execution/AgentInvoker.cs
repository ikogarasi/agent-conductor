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
                var responses = new List<ChatMessageContent>();
                await foreach (ChatMessageContent message in agent.InvokeAsync(history, cancellationToken: ct))
                {
                    responses.Add(message);
                }

                var (input, output) = ExtractTokenUsage(responses);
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
