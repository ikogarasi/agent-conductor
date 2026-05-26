using AgentConductor.Application.Plugins;
using AgentConductor.Domain.Interfaces;

namespace AgentConductor.Application.Plugins.Interfaces;

public interface IPluginRegistry
{
    public PluginInstance GetPlugin(string name, IPluginConfig pluginConfig);
}
