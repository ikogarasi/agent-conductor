using AgentConductor.Application.Responses;
using AgentConductor.Domain.Enums;

namespace AgentConductor.Orchestration.Logging;

/// <summary>Creates a per-task decision log bound to that task's id and (optional) trace.</summary>
public interface IOrchestratorLogger
{
    IDecisionLog For(Guid taskId, OrchestrationTraceBuilder? trace);
}

/// <summary>
/// The single channel through which Planner, Matcher, Router, Factory and Verifier explain themselves.
/// Every call persists an OrchestratorLog row, adds a trace step and writes an application log line,
/// so 100% of decisions are observable by construction (NFR-07).
/// </summary>
public interface IDecisionLog
{
    Guid TaskId { get; }

    Task LogAsync(
        OrchestratorDecisionType decision,
        string rationale,
        Guid? subtaskId = null,
        string agentName = "",
        object? payload = null,
        double elapsedMs = 0,
        int inputTokens = 0,
        int outputTokens = 0,
        CancellationToken ct = default);
}
