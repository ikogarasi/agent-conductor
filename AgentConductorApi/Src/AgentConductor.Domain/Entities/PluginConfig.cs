using AgentConductor.Domain.Interfaces;

namespace AgentConductor.Domain.Entities;

public class PluginConfig : IPluginConfig
{
    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string[] Models { get; set; } = [];

    public string[] GetModels() => Models;
}
