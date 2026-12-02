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

    /// <summary>Names of the values the subtask returns (as a JSON object); empty for free-form prose.</summary>
    public List<string> OutputFields { get; set; } = [];

    /// <summary>Pass/fail criteria for this subtask's result, written at planning time.</summary>
    public List<string> Verification { get; set; } = [];

    /// <summary>The independent items (see <see cref="TaskPlan.IndependentItems"/>) this subtask works on; empty for aggregation nodes.</summary>
    public List<string> Items { get; set; } = [];
}

public sealed class TaskPlan
{
    public string Rationale { get; set; } = string.Empty;

    /// <summary>Items the task asks to treat independently and alike (each company, file, city ...); empty when there are none.</summary>
    public List<string> IndependentItems { get; set; } = [];

    public List<PlannedSubtask> Subtasks { get; set; } = [];

    /// <summary>
    /// How the final answer is assembled when several subtasks have no dependants: "synthesize" (default, one model call merges
    /// the outputs) or "concatenate" (the outputs are the deliverable as they are and are joined without a model call).
    /// </summary>
    public string Assembly { get; set; } = "synthesize";
}

/// <summary>Everything the planner needs to repair a graph locally after a subtask failed for good.</summary>
public sealed record ReplanRequest(
    string TaskDescription,
    Subtask Failed,
    string FailureReason,
    IReadOnlyList<Subtask> Succeeded,
    IReadOnlyList<Subtask> Superseded,
    IReadOnlyList<string>? ReservedKeys = null,
    string? Feedback = null);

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
