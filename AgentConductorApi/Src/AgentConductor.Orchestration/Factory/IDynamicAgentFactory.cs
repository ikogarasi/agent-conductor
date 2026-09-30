using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration.Llm;
using AgentConductor.Orchestration.Matching;
using AgentConductor.Orchestration.Registry;

namespace AgentConductor.Orchestration.Factory;

public enum FactoryOutcome
{
    /// <summary>A new specialist was synthesized and registered.</summary>
    Created,
    /// <summary>The spec duplicated an existing agent, which was extended instead.</summary>
    Deduplicated,
    /// <summary>Per-task budget exhausted; the fallback agent is returned.</summary>
    LimitReached,
    /// <summary>No usable spec and no fallback available.</summary>
    Failed
}

public sealed record FactoryResult(
    FactoryOutcome Outcome,
    AgentDefinition? Agent,
    string Rationale,
    AgentSpecification? Spec = null,
    double? Similarity = null);

public sealed record DynamicAgentRequest(
    LlmTarget Target,
    AgentConfig Orchestrator,
    Subtask Subtask,
    string SessionId,
    IAgentRegistry Registry,
    MatchResult? PriorMatch);

/// <summary>Dynamic Agent Factory: synthesizes, verifies, deduplicates and registers a specialist for an unmatched subtask.</summary>
public interface IDynamicAgentFactory
{
    Task<FactoryResult> TryCreateAsync(DynamicAgentRequest request, CancellationToken ct);
}
