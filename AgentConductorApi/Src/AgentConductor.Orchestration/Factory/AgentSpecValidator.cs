using System.Text.RegularExpressions;
using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration.Tools;

namespace AgentConductor.Orchestration.Factory;

public sealed record SpecValidation(IReadOnlyList<string> Errors, IReadOnlyList<string> InvalidFields)
{
    public bool IsValid => Errors.Count == 0;
}

/// <summary>
/// Construction-time verification of a synthesized spec: catches internal inconsistencies and constraint violations
/// before an agent object exists, and names the offending fields so only those are regenerated.
/// </summary>
public sealed partial class AgentSpecValidator(IPluginCatalog _catalog)
{
    public const int MinCapabilitiesLength = 20;
    public const int MinInstructionsLength = 20;

    public SpecValidation Validate(AgentSpecification spec, IReadOnlyList<AgentDefinition> existingAgents)
    {
        var errors = new List<string>();
        var fields = new List<string>();

        if (!RoleNameRegex().IsMatch(spec.RoleName ?? string.Empty))
        {
            errors.Add($"RoleName '{spec.RoleName}' must be PascalCase letters/digits, 3-64 characters.");
            fields.Add(nameof(spec.RoleName));
        }
        else if (existingAgents.Any(a => a.Name.Equals(spec.RoleName, StringComparison.OrdinalIgnoreCase)))
        {
            errors.Add($"RoleName '{spec.RoleName}' is already used by an existing agent.");
            fields.Add(nameof(spec.RoleName));
        }

        if (string.IsNullOrWhiteSpace(spec.Capabilities) || spec.Capabilities.Trim().Length < MinCapabilitiesLength)
        {
            errors.Add("Capabilities must describe the competence in at least one sentence.");
            fields.Add(nameof(spec.Capabilities));
        }

        if (string.IsNullOrWhiteSpace(spec.Instructions) || spec.Instructions.Trim().Length < MinInstructionsLength)
        {
            errors.Add("Instructions must be a usable system prompt.");
            fields.Add(nameof(spec.Instructions));
        }

        var unknownTools = (spec.Tools ?? []).Where(t => !_catalog.Exists(t)).ToList();
        if (unknownTools.Count > 0)
        {
            errors.Add($"Unknown tools: [{string.Join(", ", unknownTools)}]. Only catalog tools may be assigned.");
            fields.Add(nameof(spec.Tools));
        }

        return new SpecValidation(errors, fields.Distinct().ToList());
    }

    /// <summary>
    /// Deterministic last-resort repair applied after regeneration still failed: fixes what can be fixed
    /// mechanically (name shape, unknown tools, duplicates). Content problems remain and make the spec unusable.
    /// </summary>
    public AgentSpecification Repair(AgentSpecification spec, IReadOnlyList<AgentDefinition> existingAgents)
    {
        string name = ToPascalCase(spec.RoleName);
        if (name.Length < 3) name = "SpecialistAgent";
        if (name.Length > 64) name = name[..64];

        string candidate = name;
        int suffix = 2;
        while (existingAgents.Any(a => a.Name.Equals(candidate, StringComparison.OrdinalIgnoreCase)))
            candidate = $"{name}{suffix++}";

        return new AgentSpecification
        {
            RoleName = candidate,
            Capabilities = spec.Capabilities?.Trim() ?? string.Empty,
            Instructions = spec.Instructions?.Trim() ?? string.Empty,
            Tools = (spec.Tools ?? [])
                .Where(_catalog.Exists)
                .Select(t => _catalog.GetAll().First(p => p.Name.Equals(t, StringComparison.OrdinalIgnoreCase)).Name)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList(),
            Tags = (spec.Tags ?? []).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().ToList()
        };
    }

    internal static string ToPascalCase(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var parts = NonAlnumRegex().Split(raw).Where(p => p.Length > 0);
        return string.Concat(parts.Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
    }

    [GeneratedRegex(@"^[A-Z][A-Za-z0-9]{2,63}$")]
    private static partial Regex RoleNameRegex();

    [GeneratedRegex(@"[^A-Za-z0-9]+")]
    private static partial Regex NonAlnumRegex();
}
