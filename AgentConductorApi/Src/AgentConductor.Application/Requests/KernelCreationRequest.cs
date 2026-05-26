using AgentConductor.Domain.Interfaces;

namespace AgentConductor.Application.Requests;

public record KernelCreationRequest(
    string AiVendorName,
    string ModelName,
    string AgentName,
    IReadOnlyCollection<IPluginConfig> Plugins)
{
    public IReadOnlyCollection<IPluginConfig> Plugins { get; } = Plugins ?? [];

    public IEnumerable<string> GetAllModels()
    {
        string[] models = [ModelName, .. Plugins.SelectMany(p => p.GetModels())];

        return models
            .Where(m => !string.IsNullOrWhiteSpace(m))
            .Distinct(StringComparer.OrdinalIgnoreCase);
    }
}
