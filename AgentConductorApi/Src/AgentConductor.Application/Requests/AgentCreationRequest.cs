using AgentConductor.Domain.Interfaces;

namespace AgentConductor.Application.Requests;

public record AgentCreationRequest(
    string Name,
    string Vendor,
    string ModelName,
    string Instructions,
    IReadOnlyCollection<IPluginConfig> Plugins
);
