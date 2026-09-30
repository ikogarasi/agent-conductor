using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Responses;
using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration.Strategies;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AgentConductor.Orchestration;

/// <summary>
/// Dispatcher: resolves the orchestrator config and delegates to the first
/// <see cref="IOrchestrationStrategy"/> that can handle it.
/// </summary>
public sealed class ChatOrchestrator(
    IAgentConfigProvider _configProvider,
    IEnumerable<IOrchestrationStrategy> _strategies,
    ILogger<ChatOrchestrator> _logger) : IChatOrchestrator
{
    public async Task<ChatOrchestrationResult> OrchestrateAsync(
        string agentName,
        string sessionId,
        ChatHistory history,
        CancellationToken ct,
        OrchestrationTraceBuilder? trace = null)
    {
        AgentConfig config = _configProvider.GetByName(agentName);

        IOrchestrationStrategy strategy = _strategies.FirstOrDefault(s => s.CanHandle(config))
            ?? throw new InvalidOperationException(
                $"No orchestration strategy registered for agent '{config.Name}' (Type={config.Type}, Strategy={config.MultiAgentStrategy}).");

        _logger.LogInformation("Orchestrating agent '{AgentName}' with strategy '{Strategy}'.", config.Name, strategy.Name);
        trace?.AddStep("orchestration_start", config.Name, $"Type={config.Type}, Strategy={strategy.Name}");

        OrchestrationResult result = await strategy.ExecuteAsync(new OrchestrationContext(config, history, sessionId, trace), ct);
        return new ChatOrchestrationResult(result.Messages, result.TaskId);
    }
}
