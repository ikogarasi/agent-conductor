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
                Description = planned.Description,
                RequiredCapabilities = string.IsNullOrWhiteSpace(planned.RequiredCapabilities)
                    ? planned.Description
                    : planned.RequiredCapabilities,
                ExpectedOutput = planned.ExpectedOutput,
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
}
