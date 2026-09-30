namespace AgentConductor.Domain.Entities;

/// <summary>
/// Describes an agent in the Agent Pool: what it can do (capabilities + tools) and how it is built (instructions, model).
/// Both YAML-configured and dynamically synthesized agents are represented by this type.
/// </summary>
public class AgentDefinition
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    /// <summary>Natural-language competence description; its embedding drives capability matching and dedup.</summary>
    public string Capabilities { get; set; } = string.Empty;

    public List<string> Tags { get; set; } = [];

    public string Instructions { get; set; } = string.Empty;

    /// <summary>Plugin names the agent is equipped with.</summary>
    public List<string> ToolSet { get; set; } = [];

    public string Vendor { get; set; } = string.Empty;

    public string ModelName { get; set; } = string.Empty;

    public bool IsDynamicallyCreated { get; set; }

    public Guid? SourceSubtaskId { get; set; }

    /// <summary>Session in which a dynamic agent was created; it stays available to that session's later tasks.</summary>
    public string? SessionId { get; set; }

    public float[] Embedding { get; set; } = [];

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Text that is embedded for matching: capabilities plus tool names.</summary>
    public string CapabilityText => ToolSet.Count == 0
        ? Capabilities
        : $"{Capabilities}\nTools: {string.Join(", ", ToolSet)}";
}
