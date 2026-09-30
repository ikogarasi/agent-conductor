using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration.Llm;

namespace AgentConductor.Orchestration.Planning;

/// <summary>A subtask as proposed by the planner, before it becomes a persisted <see cref="Subtask"/>.</summary>
public sealed class PlannedSubtask
{
    public string Key { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string RequiredCapabilities { get; set; } = string.Empty;
    public string ExpectedOutput { get; set; } = string.Empty;
    public List<string> DependsOn { get; set; } = [];
}

public sealed class TaskPlan
{
    public string Rationale { get; set; } = string.Empty;
    public List<PlannedSubtask> Subtasks { get; set; } = [];
}

/// <summary>Everything the planner needs to repair a graph locally after a subtask failed for good.</summary>
public sealed record ReplanRequest(
    string TaskDescription,
    Subtask Failed,
    string FailureReason,
    IReadOnlyList<Subtask> Succeeded,
    IReadOnlyList<Subtask> Superseded,
    IReadOnlyList<string>? ReservedKeys = null);

/// <summary>Planner / Decomposer: turns a task into a DAG of subtasks and repairs it incrementally.</summary>
public interface ITaskPlanner
{
    Task<TaskPlan> PlanAsync(LlmTarget target, string taskDescription, CancellationToken ct);

    /// <summary>
    /// Produces a replacement subgraph for <see cref="ReplanRequest.Failed"/> and its descendants only.
    /// Replacement nodes may depend on succeeded nodes (by key) or on each other; succeeded nodes are never changed.
    /// </summary>
    Task<TaskPlan> ReplanAsync(LlmTarget target, ReplanRequest request, CancellationToken ct);
}
