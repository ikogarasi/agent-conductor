namespace AgentConductor.Domain.Entities;

/// <summary>
/// Represents a single agent profile generated at runtime by the Decomposition Engine.
/// </summary>
public class DynamicAgentProfile
{
    /// <summary>
    /// The role name for this agent (e.g., "ResearcherAgent", "CodeReviewerAgent").
    /// </summary>
    public string RoleName { get; set; } = string.Empty;

    /// <summary>
    /// The system instructions (persona) the LLM generated for this agent.
    /// </summary>
    public string SystemInstructions { get; set; } = string.Empty;

    /// <summary>
    /// Plugin names this agent should be equipped with (matched against the PluginRegistry).
    /// </summary>
    public List<string> RequiredPlugins { get; set; } = [];
}
