using AgentConductor.Domain.Enums;

namespace AgentConductor.Domain.Entities;

/// <summary>Explainability record: why the orchestrator decided what it decided.</summary>
public class OrchestratorLog
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TaskId { get; set; }

    public Guid? SubtaskId { get; set; }

    public OrchestratorDecisionType DecisionType { get; set; }

    public string Rationale { get; set; } = string.Empty;

    /// <summary>Structured details (scores, thresholds, generated specs) serialized as JSON.</summary>
    public string? PayloadJson { get; set; }

    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}
