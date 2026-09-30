namespace AgentConductor.Domain.Enums;

public enum SubtaskStatus
{
    /// <summary>Waiting for at least one dependency.</summary>
    Pending,
    /// <summary>All dependencies succeeded; can be routed and executed.</summary>
    Ready,
    Running,
    Succeeded,
    Failed,
    /// <summary>Replaced by a re-planned subgraph; kept for traceability, never executed again.</summary>
    Superseded
}
