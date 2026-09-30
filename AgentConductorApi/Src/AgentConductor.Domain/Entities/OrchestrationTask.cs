using AgentConductor.Domain.Enums;

namespace AgentConductor.Domain.Entities;

/// <summary>
/// A user task handled by the Dynamic strategy. Aggregate root for its <see cref="Subtask"/>s.
/// Named OrchestrationTask to avoid clashing with System.Threading.Tasks.Task.
/// </summary>
public class OrchestrationTask
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string SessionId { get; set; } = string.Empty;

    public string OrchestratorName { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Strategy { get; set; } = "Dynamic";

    public OrchestrationTaskStatus Status { get; set; } = OrchestrationTaskStatus.Pending;

    public string? FinalResult { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? CompletedAt { get; set; }

    public List<Subtask> Subtasks { get; set; } = [];
}
