using AgentConductor.Application.Plugins.Attributes;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using System.ComponentModel;
using System.Text;
using System.Text.Json;

namespace AgentConductor.Application.Plugins.Implementations;

[Plugin("RiskMatrix")]
[Description("Registers risks and produces a prioritized risk matrix based on likelihood and impact scores.")]
public class RiskMatrixPlugin(ILogger<RiskMatrixPlugin> _logger)
{
    private readonly List<RiskEntry> _risks = [];

    [KernelFunction("RegisterRisk")]
    [Description("Registers a risk with a likelihood score (1-5) and an impact score (1-5). Returns the current risk ID.")]
    public string RegisterRisk(
        [Description("Short name or title of the risk, e.g. 'Patient record unavailability'")] string name,
        [Description("Domain or category, e.g. 'Patient Safety', 'Legal', 'Cybersecurity', 'Operations', 'Communications'")] string domain,
        [Description("Likelihood of occurrence: 1 (very unlikely) to 5 (almost certain)")] int likelihood,
        [Description("Impact severity: 1 (negligible) to 5 (catastrophic)")] int impact,
        [Description("Brief description of the risk and its consequences")] string description)
    {
        likelihood = Math.Clamp(likelihood, 1, 5);
        impact = Math.Clamp(impact, 1, 5);

        var entry = new RiskEntry(_risks.Count + 1, name, domain, likelihood, impact, description);
        _risks.Add(entry);

        _logger.LogInformation("[RiskMatrix] Registered risk #{Id}: '{Name}' (L={L}, I={I}, Score={Score})",
            entry.Id, name, likelihood, impact, entry.Score);

        return $"Risk #{entry.Id} registered. Score: {entry.Score} ({entry.Level}).";
    }

    [KernelFunction("GetPrioritizedMatrix")]
    [Description("Returns all registered risks sorted by priority score (likelihood × impact), formatted as a table with risk level indicators.")]
    public string GetPrioritizedMatrix()
    {
        if (_risks.Count == 0)
            return "No risks registered yet.";

        var sorted = _risks.OrderByDescending(r => r.Score).ToList();

        var sb = new StringBuilder();
        sb.AppendLine($"RISK MATRIX ({sorted.Count} risks registered)");
        sb.AppendLine(new string('─', 90));
        sb.AppendLine($"{"#",-4} {"Level",-10} {"Score",-6} {"Domain",-18} {"L",-3} {"I",-3} {"Name",-30} Description");
        sb.AppendLine(new string('─', 90));

        foreach (var r in sorted)
        {
            string indicator = r.Level switch
            {
                "CRITICAL" => "[!!!]",
                "HIGH"     => "[!! ]",
                "MEDIUM"   => "[!  ]",
                _          => "[   ]"
            };
            sb.AppendLine($"{r.Id,-4} {indicator} {r.Level,-6} {r.Score,-6} {r.Domain,-18} {r.Likelihood,-3} {r.Impact,-3} {r.Name,-30} {r.Description}");
        }

        sb.AppendLine(new string('─', 90));
        sb.AppendLine($"Critical: {sorted.Count(r => r.Level == "CRITICAL")}  " +
                      $"High: {sorted.Count(r => r.Level == "HIGH")}  " +
                      $"Medium: {sorted.Count(r => r.Level == "MEDIUM")}  " +
                      $"Low: {sorted.Count(r => r.Level == "LOW")}");

        _logger.LogInformation("[RiskMatrix] Matrix requested: {Count} risks.", sorted.Count);
        return sb.ToString();
    }

    [KernelFunction("GetRisksAsJson")]
    [Description("Returns all registered risks as a JSON array, useful for passing structured risk data to other agents.")]
    public string GetRisksAsJson()
    {
        return JsonSerializer.Serialize(_risks.OrderByDescending(r => r.Score),
            new JsonSerializerOptions { WriteIndented = true });
    }

    private record RiskEntry(int Id, string Name, string Domain, int Likelihood, int Impact, string Description)
    {
        public int Score => Likelihood * Impact;
        public string Level => Score switch
        {
            >= 20 => "CRITICAL",
            >= 12 => "HIGH",
            >= 6  => "MEDIUM",
            _     => "LOW"
        };
    }
}
