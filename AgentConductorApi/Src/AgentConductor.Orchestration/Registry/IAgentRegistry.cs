using AgentConductor.Domain.Entities;
using Microsoft.SemanticKernel.Agents;
using AgentDefinition = AgentConductor.Domain.Entities.AgentDefinition;

namespace AgentConductor.Orchestration.Registry;

/// <summary>
/// Agent Pool / Registry for one orchestration run: the statically configured agents of the Dynamic orchestrator,
/// the dynamic agents previously synthesized in the same session, and any agent synthesized during this run.
/// </summary>
public interface IAgentRegistry
{
    /// <summary>Seeds the pool from the orchestrator's YAML agent list and the session's persisted dynamic agents.</summary>
    Task InitializeAsync(AgentConfig orchestrator, string sessionId, CancellationToken ct);

    IReadOnlyList<AgentDefinition> Agents { get; }

    /// <summary>Number of agents synthesized during the current run (budget accounting).</summary>
    int DynamicAgentsCreatedThisRun { get; }

    AgentDefinition? FindByName(string name);

    /// <summary>Embeds (if needed), persists (if dynamic) and adds a new agent to the pool.</summary>
    Task<AgentDefinition> RegisterAsync(AgentDefinition definition, CancellationToken ct);

    /// <summary>Re-embeds and persists an existing agent whose capabilities/tools were extended.</summary>
    Task UpdateAsync(AgentDefinition definition, CancellationToken ct);

    /// <summary>Returns the live SK agent for a definition, building it on first use.</summary>
    Task<ChatCompletionAgent> GetOrCreateAgentAsync(AgentDefinition definition, CancellationToken ct);
}
