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
}
