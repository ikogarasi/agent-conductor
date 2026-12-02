using AgentConductor.Domain.Enums;

namespace AgentConductor.Domain.Entities;

/// <summary>
/// A node of the task DAG. <see cref="DependsOn"/> are the ids of predecessor subtasks whose outputs
/// this node receives as input (variable binding).
/// </summary>
public class Subtask
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TaskId { get; set; }

    /// <summary>Short stable key assigned by the planner (e.g. "s1"); used in prompts instead of GUIDs.</summary>
    public string Key { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    /// <summary>Natural-language description of the competence needed; embedded for capability matching.</summary>
    public string RequiredCapabilities { get; set; } = string.Empty;

    /// <summary>What the node must produce (free text or a list of expected fields).</summary>
    public string ExpectedOutput { get; set; } = string.Empty;

    public List<Guid> DependsOn { get; set; } = [];

    /// <summary>
    /// Names of the values this node must return. When non-empty the node answers with a JSON object holding exactly
    /// these keys, and downstream nodes address them as <c>key.name</c> (named, structured data flow).
    /// </summary>
    public List<string> OutputFields { get; set; } = [];

    /// <summary>
    /// Pass/fail criteria written by the planner together with the subtask (verification-aware planning):
    /// the contract the output is checked against, fixed before the node runs.
    /// </summary>
    public List<string> VerificationCriteria { get; set; } = [];

    /// <summary>The subtask this one replaced during re-planning, if any.</summary>
    public Guid? ParentSubtaskId { get; set; }

    public Guid? AssignedAgentId { get; set; }

    public string? AssignedAgentName { get; set; }

    public SubtaskStatus Status { get; set; } = SubtaskStatus.Pending;

    public string? Output { get; set; }

    public string? FailureReason { get; set; }

    public int Attempt { get; set; }

    public int Order { get; set; }

    public List<ExecutionStep> ExecutionSteps { get; set; } = [];
}
