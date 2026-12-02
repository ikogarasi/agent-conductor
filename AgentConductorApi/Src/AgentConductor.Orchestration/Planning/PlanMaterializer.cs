using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;

namespace AgentConductor.Orchestration.Planning;

/// <summary>
/// Converts planner output (key-based) into <see cref="Subtask"/> entities (id-based) and validates the result.
/// Key resolution failures are reported as graph errors instead of silently dropping dependencies.
/// </summary>
public static class PlanMaterializer
{
    public static List<Subtask> Materialize(TaskPlan plan, Guid taskId, IReadOnlyList<Subtask>? existing = null)
    {
        DisambiguateKeys(plan, (existing ?? []).Select(s => s.Key));
        var keyToId = (existing ?? []).ToDictionary(s => s.Key, s => s.Id, StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        var created = new List<Subtask>();

        int order = existing?.Count > 0 ? existing.Max(s => s.Order) + 1 : 0;
        foreach (var planned in plan.Subtasks)
        {
            if (string.IsNullOrWhiteSpace(planned.Key))
                errors.Add("A planned subtask has an empty key.");
            else if (keyToId.ContainsKey(planned.Key))
                errors.Add($"Planned subtask key '{planned.Key}' is already in use.");

            var subtask = new Subtask
            {
                TaskId = taskId,
                Key = planned.Key,
                Description = WithItems(planned),
                RequiredCapabilities = string.IsNullOrWhiteSpace(planned.RequiredCapabilities)
                    ? planned.Description
                    : planned.RequiredCapabilities,
                ExpectedOutput = planned.ExpectedOutput,
                OutputFields = Clean(planned.OutputFields),
                VerificationCriteria = Clean(planned.Verification),
                Status = SubtaskStatus.Pending,
                Order = order++
            };
            created.Add(subtask);
            if (!string.IsNullOrWhiteSpace(planned.Key))
                keyToId[planned.Key] = subtask.Id;
        }

        for (int i = 0; i < created.Count; i++)
        {
            foreach (string depKey in plan.Subtasks[i].DependsOn)
            {
                if (keyToId.TryGetValue(depKey, out Guid depId))
                    created[i].DependsOn.Add(depId);
                else
                    errors.Add($"Subtask '{created[i].Key}' depends on unknown key '{depKey}'.");
            }
        }

        if (errors.Count > 0)
            throw new InvalidTaskGraphException(errors);

        return created;
    }

    /// <summary>
    /// The planner names the item(s) a fan-out subtask works on in "items", and descriptions such as "the incident named in 'items'"
    /// would otherwise reach the executing agent without the item. Items missing from the description are appended to it.
    /// </summary>
    private static string WithItems(PlannedSubtask planned)
    {
        var missing = Clean(planned.Items)
            .Where(i => !planned.Description.Contains(i, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return missing.Count == 0 ? planned.Description : $"{planned.Description} Item(s) to handle: {string.Join("; ", missing)}.";
    }

    private static List<string> Clean(IEnumerable<string>? values) =>
        (values ?? []).Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>
    /// A re-plan must not reuse a key already in the graph. Models still do, especially when two failed
    /// nodes are repaired in one wave and the second plan cannot see the first plan's new keys.
    /// Colliding keys are renamed and edges inside the new plan follow the rename; edges to existing
    /// keys are left untouched.
    /// </summary>
    public static void DisambiguateKeys(TaskPlan plan, IEnumerable<string> reserved)
    {
        var used = new HashSet<string>(
            reserved.Where(k => !string.IsNullOrWhiteSpace(k)),
            StringComparer.OrdinalIgnoreCase);
        var assigned = new string[plan.Subtasks.Count];

        for (int i = 0; i < plan.Subtasks.Count; i++)
        {
            string original = plan.Subtasks[i].Key?.Trim() ?? string.Empty;
            string key = string.IsNullOrWhiteSpace(original) ? "n" : original;
            if (used.Contains(key))
            {
                int n = 2;
                string candidate;
                do candidate = $"{key}_{n++}";
                while (used.Contains(candidate));
                key = candidate;
            }

            used.Add(key);
            assigned[i] = key;
        }

        var kept = new HashSet<string>(assigned, StringComparer.OrdinalIgnoreCase);
        var renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < plan.Subtasks.Count; i++)
        {
            string original = plan.Subtasks[i].Key?.Trim() ?? string.Empty;
            plan.Subtasks[i].Key = assigned[i];
            if (original.Length > 0
                && !original.Equals(assigned[i], StringComparison.OrdinalIgnoreCase)
                && !kept.Contains(original)
                && !renames.ContainsKey(original))
            {
                renames[original] = assigned[i];
            }
        }

        if (renames.Count == 0) return;

        foreach (var planned in plan.Subtasks)
        {
            planned.DependsOn = planned.DependsOn
                .Select(d => renames.TryGetValue(d, out string? renamed) ? renamed : d)
                .ToList();
        }
    }
}
