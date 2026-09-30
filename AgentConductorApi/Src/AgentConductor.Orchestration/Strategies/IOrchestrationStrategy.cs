using AgentConductor.Domain.Entities;

namespace AgentConductor.Orchestration.Strategies;

/// <summary>
/// Strategy pattern entry point: one implementation per orchestration strategy
/// (Single Agent, Sequential, GroupChat, Dynamic). New strategies are added by
/// registering another implementation; the dispatcher never changes.
/// </summary>
public interface IOrchestrationStrategy
{
    /// <summary>Human-readable strategy name used in traces and metrics.</summary>
    string Name { get; }

    /// <summary>Returns true when this strategy is responsible for the given orchestrator config.</summary>
    bool CanHandle(AgentConfig config);

    Task<OrchestrationResult> ExecuteAsync(OrchestrationContext context, CancellationToken ct);
}
