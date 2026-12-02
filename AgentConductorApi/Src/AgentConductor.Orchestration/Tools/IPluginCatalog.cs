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

/// <summary>
/// Restricts the tool catalog for the current orchestration run (flows with async calls). A Dynamic orchestrator that
/// lists plugins in its configuration only lets the planner and the factory use those; without a scope all tools are visible.
/// </summary>
public static class PluginScope
{
    private static readonly AsyncLocal<IReadOnlySet<string>?> Allowed = new();

    public static IReadOnlySet<string>? Current => Allowed.Value;

    public static IDisposable Begin(IEnumerable<string> names)
    {
        var set = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var previous = Allowed.Value;
        Allowed.Value = set.Count == 0 ? null : set;
        return new Restore(previous);
    }

    private sealed class Restore(IReadOnlySet<string>? previous) : IDisposable
    {
        public void Dispose() => Allowed.Value = previous;
    }
}

public sealed class ReflectionPluginCatalog : IPluginCatalog
{
    private readonly Lazy<IReadOnlyList<PluginDescriptor>> _plugins = new(Scan);

    private IReadOnlyList<PluginDescriptor> Visible =>
        PluginScope.Current is { } allowed
            ? _plugins.Value.Where(p => allowed.Contains(p.Name)).ToList()
            : _plugins.Value;

    public IReadOnlyList<PluginDescriptor> GetAll() => Visible;

    public bool Exists(string name) =>
        Visible.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public string Describe() => Visible.Count == 0
        ? "(no tools available)"
        : string.Join("\n", Visible.Select(p => $"- {p.Name}: {p.Description}"));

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
