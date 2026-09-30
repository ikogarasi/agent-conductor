namespace AgentConductor.Orchestration.Factory;

/// <summary>
/// What the meta-agent synthesizes for a new specialist. Only the prompt (role + instructions) and the tool subset
/// are generated; invocation, history and model plumbing are reused from the existing agent infrastructure.
/// </summary>
public sealed class AgentSpecification
{
    public string RoleName { get; set; } = string.Empty;

    /// <summary>Competence statement used for matching and dedup.</summary>
    public string Capabilities { get; set; } = string.Empty;

    /// <summary>System prompt of the new agent.</summary>
    public string Instructions { get; set; } = string.Empty;

    /// <summary>Minimal subset of catalog tools the agent needs.</summary>
    public List<string> Tools { get; set; } = [];

    public List<string> Tags { get; set; } = [];

    public string CapabilityText => Tools.Count == 0
        ? Capabilities
        : $"{Capabilities}\nTools: {string.Join(", ", Tools)}";
}
