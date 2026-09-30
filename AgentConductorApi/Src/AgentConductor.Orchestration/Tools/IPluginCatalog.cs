using System.ComponentModel;
using System.Reflection;
using AgentConductor.Application.Plugins.Attributes;

namespace AgentConductor.Orchestration.Tools;

public sealed record PluginDescriptor(string Name, string Description);

/// <summary>Global catalog of tools the factory may hand to a synthesized agent.</summary>
public interface IPluginCatalog
{
    IReadOnlyList<PluginDescriptor> GetAll();

    bool Exists(string name);

    /// <summary>One line per tool, ready to drop into a prompt.</summary>
    string Describe();
}

public sealed class ReflectionPluginCatalog : IPluginCatalog
{
    private readonly Lazy<IReadOnlyList<PluginDescriptor>> _plugins = new(Scan);

    public IReadOnlyList<PluginDescriptor> GetAll() => _plugins.Value;

    public bool Exists(string name) =>
        _plugins.Value.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public string Describe() => _plugins.Value.Count == 0
        ? "(no tools available)"
        : string.Join("\n", _plugins.Value.Select(p => $"- {p.Name}: {p.Description}"));

    private static IReadOnlyList<PluginDescriptor> Scan() =>
        typeof(PluginAttribute).Assembly
            .GetTypes()
            .Select(t => (Type: t, Attr: t.GetCustomAttribute<PluginAttribute>()))
            .Where(x => x.Attr is not null)
            .Select(x => new PluginDescriptor(
                x.Attr!.Name,
                x.Type.GetCustomAttribute<DescriptionAttribute>()?.Description ?? string.Empty))
            .OrderBy(p => p.Name)
            .ToList();
}
