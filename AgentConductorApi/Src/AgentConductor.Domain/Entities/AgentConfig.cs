using AgentConductor.Domain.Enums;

namespace AgentConductor.Domain.Entities;

public class AgentConfig
{
    public string Name { get; set; } = string.Empty;

    public string Vendor { get; set; } = string.Empty;

    public string ModelName { get; set; } = string.Empty;

    public string Instructions { get; set; } = string.Empty;

    public List<PluginConfig> Plugins { get; set; } = [];

    public AgentType Type { get; set; }

    public string[] Agents { get; set; } = [];

    public string SelectionInstructions { get; set; } = string.Empty;

    public string TerminalInstructions { get; set; } = string.Empty;

    public MultiAgentStrategy MultiAgentStrategy { get; set; }

    /// <summary>
    /// Competence description used by the capability matcher. Optional: when empty, the instructions are used.
    /// </summary>
    public string Capabilities { get; set; } = string.Empty;

    /// <summary>
    /// Dynamic orchestrators only: name of the general-purpose agent used when no agent matches and the
    /// dynamic agent budget is exhausted.
    /// </summary>
    public string FallbackAgent { get; set; } = string.Empty;

    /// <summary>
    /// Optional label grouping the Single / Sequential / GroupChat / Dynamic variants that solve the same task.
    /// Orchestrators sharing a scenario can be run side by side by the comparison endpoint (FR-09).
    /// </summary>
    public string Scenario { get; set; } = string.Empty;
}
