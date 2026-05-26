using AgentConductor.Domain.Enums;
using AgentConductor.Domain.Interfaces;

namespace AgentConductor.Domain.Entities;

public class Agent(
    int Id,
    string Name,
    string Vendor,
    string ModelName,
    string Instructions,
    ICollection<IPluginConfig> Plugins,
    AgentType Type,
    string[] Agents,
    string SelectionInstructions,
    string TerminalInstructions,
    string MultiAgentStrategy
);
