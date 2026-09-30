namespace AgentConductor.Domain.Entities;

/// <summary>One attempt of one agent at one subtask.</summary>
public class ExecutionStep
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid SubtaskId { get; set; }

    public Guid? AgentId { get; set; }

    public string AgentName { get; set; } = string.Empty;

    public string Input { get; set; } = string.Empty;

    public string? Output { get; set; }

    public DateTime StartedAt { get; set; } = DateTime.UtcNow;

    public DateTime? FinishedAt { get; set; }

    public bool Success { get; set; }

    public string? ErrorMessage { get; set; }

    public int InputTokens { get; set; }

    public int OutputTokens { get; set; }
}
