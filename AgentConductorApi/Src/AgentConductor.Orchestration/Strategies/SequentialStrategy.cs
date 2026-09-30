using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;
using AgentConductor.Orchestration.Execution;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AgentConductor.Orchestration.Strategies;

/// <summary>
/// Static pipeline: agents run in configured order, each receiving the full output of its predecessors.
/// </summary>
public sealed class SequentialStrategy(
    IChildAgentBuilder _agentBuilder,
    IAgentInvoker _invoker,
    ILogger<SequentialStrategy> _logger) : IOrchestrationStrategy
{
    public string Name => "Sequential";

    public bool CanHandle(AgentConfig config) =>
        config.Type == AgentType.MultiAgent && config.MultiAgentStrategy == MultiAgentStrategy.Sequential;

    public async Task<OrchestrationResult> ExecuteAsync(OrchestrationContext context, CancellationToken ct)
    {
        List<ChatCompletionAgent> agents = await _agentBuilder.BuildChildrenAsync(context.Config, context.Trace);
        var messages = await RunPipelineAsync(agents, context.TaskText, context.Trace, ct);
        return new OrchestrationResult(messages);
    }

    /// <summary>Exposed so other strategies can reuse the pipeline mechanics for an ad-hoc agent list.</summary>
    public async Task<ChatMessageContent[]> RunPipelineAsync(
        List<ChatCompletionAgent> agents,
        string task,
        Application.Responses.OrchestrationTraceBuilder? trace,
        CancellationToken ct)
    {
        var responses = new List<ChatMessageContent>();
        ChatHistory pipelineHistory = [];
        pipelineHistory.AddUserMessage(task);

        _logger.LogInformation("Starting sequential pipeline with {Count} agents.", agents.Count);
        trace?.AddStep("pipeline_start", "",
            $"Sequential pipeline with {agents.Count} agents: [{string.Join(" → ", agents.Select(a => a.Name))}]");

        foreach (ChatCompletionAgent agent in agents)
        {
            _logger.LogInformation("[Sequential] Invoking agent '{AgentName}' with history ({Count} messages).",
                agent.Name, pipelineHistory.Count);
            trace?.BeginStep();

            AgentInvocationResult result = await _invoker.InvokeAsync(agent, pipelineHistory, ct);
            string agentOutput = result.Text;

            _logger.LogInformation("[Sequential] Agent '{AgentName}' responded ({Length} chars), tokens: {Input}in/{Output}out.",
                agent.Name, agentOutput.Length, result.InputTokens, result.OutputTokens);

            trace?.AddStep("agent_responded", agent.Name!,
                $"History: {pipelineHistory.Count} msgs → Output: {agentOutput.Length} chars, tokens: {result.InputTokens}in/{result.OutputTokens}out. Preview: {SingleAgentStrategy.Preview(agentOutput)}",
                result.InputTokens, result.OutputTokens);

            responses.AddRange(result.Messages);
            pipelineHistory.Add(new ChatMessageContent(AuthorRole.User, $"[{agent.Name}]: {agentOutput}") { AuthorName = agent.Name });
        }

        _logger.LogInformation("Sequential pipeline completed with {Count} response(s).", responses.Count);
        trace?.AddStep("pipeline_complete", "", $"Sequential pipeline finished with {responses.Count} total response(s)");
        return [.. responses];
    }
}
