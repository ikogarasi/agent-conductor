namespace AgentConductor.Domain.Enums;

/// <summary>Kinds of decisions the orchestrator must explain (FR-08 / NFR-07).</summary>
public enum OrchestratorDecisionType
{
    Decomposition,
    CapabilityMatch,
    Routing,
    AgentCreated,
    AgentDeduplicated,
    FallbackAgent,
    Verification,
    Replanning,
    Aggregation
}
