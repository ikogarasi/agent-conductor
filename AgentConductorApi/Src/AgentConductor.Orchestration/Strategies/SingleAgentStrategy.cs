using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;
using AgentConductor.Orchestration.Execution;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.Agents;

namespace AgentConductor.Orchestration.Strategies;

/// <summary>Baseline: one agent with its configured tools answers the whole task.</summary>
public sealed class SingleAgentStrategy(
    IChildAgentBuilder _agentBuilder,
    IAgentInvoker _invoker,
    ILogger<SingleAgentStrategy> _logger) : IOrchestrationStrategy
{
    public string Name => "SingleAgent";

    public bool CanHandle(AgentConfig config) => config.Type == AgentType.SingleAgent;

    public async Task<OrchestrationResult> ExecuteAsync(OrchestrationContext context, CancellationToken ct)
    {
        var trace = context.Trace;
        ChatCompletionAgent agent = await _agentBuilder.BuildAsync(context.Config, trace);

        trace?.BeginStep();
        AgentInvocationResult result = await _invoker.InvokeAsync(agent, context.History, ct);

        trace?.AddStep("agent_responded", context.Config.Name,
            $"{result.Messages.Count} message(s), tokens: {result.InputTokens}in/{result.OutputTokens}out. Preview: {Preview(result.Text)}",
            result.InputTokens, result.OutputTokens);

        _logger.LogInformation("Single agent '{AgentName}' produced {Count} response(s), tokens: {Input}in/{Output}out.",
            context.Config.Name, result.Messages.Count, result.InputTokens, result.OutputTokens);

        return new OrchestrationResult([.. result.Messages]);
    }

    internal static string Preview(string text) => text.Length > 200 ? text[..200] + "..." : text;
}
