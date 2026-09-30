using System.Text;
using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration.Llm;
using AgentConductor.Orchestration.Tools;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AgentConductor.Orchestration.Planning;

/// <summary>
/// LLM-backed planner. The model is used as a semantic parser (task text to graph JSON); all ordering
/// decisions are then made deterministically by <see cref="TaskGraph"/>.
/// </summary>
public sealed class LlmTaskPlanner(
    IStructuredLlmClient _llm,
    IPluginCatalog _plugins,
    IOptions<DynamicOrchestrationOptions> _options,
    ILogger<LlmTaskPlanner> _logger) : ITaskPlanner
{
    private const string SystemPrompt = """
        You are the planner of a multi-agent system. You decompose a task into a directed acyclic graph of subtasks.
        Each subtask is executed by one specialised agent. You never execute anything yourself.
        Respond with ONLY a JSON object, no markdown, no commentary.
        """;

    public async Task<TaskPlan> PlanAsync(LlmTarget target, string taskDescription, CancellationToken ct)
    {
        int max = _options.Value.MaxSubtasks;
        string prompt = $$"""
            Decompose the TASK below into between 1 and {{max}} subtasks.

            Rules:
            - Each subtask is atomic: one agent with one clear competence can complete it in a single response.
            - "dependsOn" lists ONLY the subtasks whose OUTPUT this subtask needs as INPUT. Independent subtasks must not depend on each other so they can run in parallel.
            - "requiredCapabilities": describe the competence, domain knowledge and tools the executing agent needs (2-3 sentences). This text is matched against agent profiles, so be specific about the domain.
            - "expectedOutput": what the subtask must deliver (format, required fields or sections).
            - Keys are short and unique: "s1", "s2", ...
            - Include a final subtask that produces the deliverable the user asked for, depending on the subtasks it consolidates.
            - Do not add subtasks for coordination, planning or review of the plan itself.

            Tools that agents may be equipped with:
            {{_plugins.Describe()}}

            JSON schema:
            {
              "rationale": "why this decomposition (1-3 sentences)",
              "subtasks": [
                { "key": "s1", "description": "...", "requiredCapabilities": "...", "expectedOutput": "...", "dependsOn": [] }
              ]
            }

            TASK:
            {{taskDescription}}
            """;

        TaskPlan? plan = await _llm.CompleteJsonAsync<TaskPlan>(target, SystemPrompt, prompt, ct);
        return Sanitize(plan, taskDescription);
    }

    public async Task<TaskPlan> ReplanAsync(LlmTarget target, ReplanRequest request, CancellationToken ct)
    {
        var sb = new StringBuilder();
        sb.AppendLine("A subtask of the plan below FAILED. Produce a REPLACEMENT subgraph for the failed subtask and the subtasks that depended on it.");
        sb.AppendLine();
        sb.AppendLine("Rules:");
        sb.AppendLine("- Do NOT re-do completed subtasks. Replacement subtasks may depend on completed subtasks by their key, or on each other.");
        sb.AppendLine("- Use NEW unique keys (e.g. \"r1\", \"r2\", ...). Never reuse a key listed under KEYS ALREADY USED.");
        sb.AppendLine("- Address the failure reason: split the work differently, change the required competence, or relax the expected output.");
        sb.AppendLine("- The replacement must still lead to the final deliverable that the superseded subtasks were supposed to produce.");
        sb.AppendLine($"- Produce between 1 and {Math.Max(1, _options.Value.MaxSubtasks - request.Succeeded.Count)} subtasks.");
        sb.AppendLine();
        sb.AppendLine("ORIGINAL TASK:");
        sb.AppendLine(request.TaskDescription);
        sb.AppendLine();
        sb.AppendLine("COMPLETED SUBTASKS (available as dependencies):");
        foreach (var s in request.Succeeded)
            sb.AppendLine($"- {s.Key}: {s.Description}\n  output preview: {Preview(s.Output)}");
        sb.AppendLine();
        sb.AppendLine("FAILED SUBTASK:");
        sb.AppendLine($"- {request.Failed.Key}: {request.Failed.Description}");
        sb.AppendLine($"  required capabilities: {request.Failed.RequiredCapabilities}");
        sb.AppendLine($"  expected output: {request.Failed.ExpectedOutput}");
        sb.AppendLine($"  failure reason: {request.FailureReason}");
        sb.AppendLine();
        sb.AppendLine("SUPERSEDED SUBTASKS (must be replaced, keys unavailable):");
        foreach (var s in request.Superseded)
            sb.AppendLine($"- {s.Key}: {s.Description} (expected: {s.ExpectedOutput})");
        sb.AppendLine();
        sb.AppendLine("KEYS ALREADY USED (including nodes added by earlier re-plans; do not reuse any of them):");
        foreach (string key in ReservedKeys(request))
            sb.AppendLine($"- {key}");
        sb.AppendLine();
        sb.AppendLine("Tools that agents may be equipped with:");
        sb.AppendLine(_plugins.Describe());
        sb.AppendLine();
        sb.AppendLine("""
            JSON schema:
            {
              "rationale": "what changed and why",
              "subtasks": [
                { "key": "r1", "description": "...", "requiredCapabilities": "...", "expectedOutput": "...", "dependsOn": ["s1"] }
              ]
            }
            """);

        TaskPlan? plan = await _llm.CompleteJsonAsync<TaskPlan>(target, SystemPrompt, sb.ToString(), ct);
        if (plan is null || plan.Subtasks.Count == 0)
        {
            // Degrade gracefully: retry the same node with the failure reason folded into its description.
            _logger.LogWarning("[Planner] Re-plan produced no subtasks; falling back to a single retry node for '{Key}'.", request.Failed.Key);
            plan = new TaskPlan
            {
                Rationale = "Planner returned no replacement; retrying the failed subtask with failure context.",
                Subtasks =
                [
                    new PlannedSubtask
                    {
                        Key = request.Failed.Key + "_retry",
                        Description = $"{request.Failed.Description}\nPrevious attempt failed because: {request.FailureReason}. Avoid that failure.",
                        RequiredCapabilities = request.Failed.RequiredCapabilities,
                        ExpectedOutput = request.Failed.ExpectedOutput,
                        DependsOn = request.Succeeded.Where(s => request.Failed.DependsOn.Contains(s.Id)).Select(s => s.Key).ToList()
                    }
                ]
            };
        }

        return plan;
    }

    private TaskPlan Sanitize(TaskPlan? plan, string taskDescription)
    {
        if (plan is null || plan.Subtasks.Count == 0)
        {
            _logger.LogWarning("[Planner] Decomposition failed or was empty; falling back to a single subtask.");
            return new TaskPlan
            {
                Rationale = "Planner output was unusable; executing the task as one subtask.",
                Subtasks =
                [
                    new PlannedSubtask
                    {
                        Key = "s1",
                        Description = taskDescription,
                        RequiredCapabilities = "General-purpose assistant able to complete the task end to end.",
                        ExpectedOutput = "A complete answer to the task."
                    }
                ]
            };
        }

        if (plan.Subtasks.Count > _options.Value.MaxSubtasks)
            _logger.LogWarning("[Planner] Plan has {Count} subtasks, above the configured maximum {Max}.", plan.Subtasks.Count, _options.Value.MaxSubtasks);

        return plan;
    }

    private static IEnumerable<string> ReservedKeys(ReplanRequest request)
    {
        if (request.ReservedKeys is { Count: > 0 })
            return request.ReservedKeys;

        return request.Succeeded.Select(s => s.Key)
            .Concat(request.Superseded.Select(s => s.Key))
            .Append(request.Failed.Key)
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static string Preview(string? text) =>
        string.IsNullOrEmpty(text) ? "(empty)" : text.Length > 400 ? text[..400] + "..." : text;
}
