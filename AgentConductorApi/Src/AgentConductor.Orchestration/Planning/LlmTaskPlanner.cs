using System.Text;
using System.Text.Json;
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
            - Fan-out: if the task asks for the same kind of work on several independent items (companies, files, cities, products ...), list them in "independentItems" and create ONE subtask per item, each naming its item in "items". If there are more items than the subtask limit allows, group them evenly (several items per subtask). Never create a subtask only for "applying corrections" or "checking" across all items when each item's own subtask can do it. Aggregation and final subtasks leave "items" empty.
            - "requiredCapabilities": describe the competence, domain knowledge and tools the executing agent needs (2-3 sentences). This text is matched against agent profiles, so be specific about the domain.
            - "expectedOutput": what the subtask must deliver (format, required fields or sections).
            - "outputFields": ONLY for an intermediate subtask whose result other subtasks consume as data: the names of the values it returns (lowerCamelCase, e.g. ["products", "priceRange"]). The agent then answers with a JSON object holding exactly these keys, and dependent subtasks refer to them as "s1.products" in their description. Use it only when the subtask always returns exactly ONE record; never for a lookup that can return several results or none (such as searching for notices), and leave it empty for the final deliverable and for free-form prose. Searches that list options (hotels, restaurants, flights) never get outputFields. If you do declare outputFields, they must contain every value the subtask's criteria mention (for example name, city and dates, not only a total), and the criteria may refer only to those fields.
            - "verification": 1-3 pass/fail criteria that a reviewer can check against the output without seeing anything else, derived from the expected output and the user's task (e.g. "lists at least three named products with a price each"). No vague criteria such as "high quality". Phrase criteria as minimums ("contains at least ...") and never count an identifying label (such as the entity name) as one of the requested fields. Require only what the listed tools can actually supply: read the tool descriptions, and do not demand details they do not return (for example exact times, airline names, booking numbers, availability on a given date, opening hours or reservations). Directory-style tools list options; they do not confirm availability, so never make 'available on <date>' a criterion. Do not invent quantity minimums the user did not ask for (such as 'at least three options'): when the task needs one choice, one option is enough.
            - Criteria describe the content of the OUTPUT only. Never write a criterion about the process or the source ("uses the internal archive", "applies corrections", "verified against ...", "based on tool results"): a reviewer sees only the output and cannot check it. If a correction or source matters, require the output to state the value after correction, or to carry a note naming it.
            - Parameters the tools cannot take (the departure city, exact travel dates, a number of restaurants or hotels): do not make them criteria. Ask for what the tools return and let the output state what differs from the request (for example a different departure airport or fewer options).
            - Keys are short and unique: "s1", "s2", ...
            - Search subtasks need only the prices the tools return (per person, per night); do not require a total for several travellers or nights in a search criterion, because totals are computed afterwards by the consolidating subtask.
            - Every subtask is unconditional: never write 'if X found nothing, then ...' or 'only if ...'; a plan step either always runs or is not in the plan.
            - Plan only work that the listed tools can supply data for. Do not add subtasks or criteria for information no tool provides (local transport fares, travel times, distances, street addresses, opening hours, reservations); leave it out, or let the final subtask state that it was not looked up.
            - "assembly": use "concatenate" ONLY when the deliverable is exactly the outputs of the independent per-item subtasks one after another (for example one report or section per item) and nothing has to be merged, compared, totalled or reformatted across items. Then the plan has NO consolidating final subtask: the outputs of the per-item subtasks are joined as they are, so each of them must be written as a finished section of the final answer in the format the user asked for. In every other case use "synthesize".
            - Unless "assembly" is "concatenate", include a final subtask that produces the deliverable the user asked for, depending on the subtasks it consolidates.
            - Do not add subtasks for coordination, planning or review of the plan itself.

            Tools that agents may be equipped with:
            {{_plugins.Describe()}}

            JSON schema:
            {
              "rationale": "why this decomposition (1-3 sentences)",
              "assembly": "synthesize",
              "independentItems": [],
              "subtasks": [
                { "key": "s1", "description": "...", "requiredCapabilities": "...", "expectedOutput": "...", "outputFields": [], "verification": ["..."], "dependsOn": [], "items": [] }
              ]
            }

            TASK:
            {{taskDescription}}
            """;

        TaskPlan plan = Sanitize(await _llm.CompleteJsonAsync<TaskPlan>(target, SystemPrompt, prompt, ct), taskDescription);

        // Plan-quality gate: one corrective retry when per-item work was lumped together instead of fanned out.
        string? problem = CheckFanOut(plan, max);
        if (problem is null) return plan;

        _logger.LogInformation("[Planner] Fan-out check failed ({Problem}); asking for one corrected plan.", problem);
        string retryPrompt = prompt + $"""

            YOUR PREVIOUS PLAN WAS REJECTED: {problem}
            Previous plan:
            {JsonSerializer.Serialize(plan)}
            Produce a corrected plan that follows the fan-out rule.
            """;
        TaskPlan? second = await _llm.CompleteJsonAsync<TaskPlan>(target, SystemPrompt, retryPrompt, ct);
        if (second is null || second.Subtasks.Count == 0)
        {
            plan.Rationale += $" [Fan-out check failed, retry unusable: {problem}]";
            return plan;
        }

        string? secondProblem = CheckFanOut(second, max);
        second.Rationale += secondProblem is null
            ? " [Fan-out check: plan corrected on retry.]"
            : $" [Fan-out check failed after retry: {secondProblem}]";
        return second;
    }

    /// <summary>
    /// Structural plan-quality check: every independent item must be handled, and no subtask may handle more items
    /// than the subtask limit forces (one per subtask when they fit). Returns the problem, or null when the plan is fine.
    /// </summary>
    internal static string? CheckFanOut(TaskPlan plan, int maxSubtasks)
    {
        static string Norm(string s) => s.Trim().ToLowerInvariant();
        var items = plan.IndependentItems.Select(Norm).Where(s => s.Length > 0).Distinct().ToList();
        if (items.Count < 2) return null;

        int slots = Math.Max(1, maxSubtasks - 1); // one slot is kept for the final consolidation
        int perSubtask = (int)Math.Ceiling(items.Count / (double)Math.Min(items.Count, slots));

        var covered = new HashSet<string>();
        var problems = new List<string>();
        foreach (PlannedSubtask s in plan.Subtasks)
        {
            var own = s.Items.Select(Norm).Where(i => items.Contains(i)).Distinct().ToList();
            covered.UnionWith(own);
            if (own.Count > perSubtask)
                problems.Add($"subtask {s.Key} handles {own.Count} items but at most {perSubtask} per subtask are allowed");
        }

        var missing = items.Where(i => !covered.Contains(i)).ToList();
        if (missing.Count > 0)
            problems.Add($"no subtask handles: {string.Join(", ", missing)}");

        return problems.Count == 0 ? null : string.Join("; ", problems) + $". There are {items.Count} independent items and up to {maxSubtasks} subtasks are allowed.";
    }

    public async Task<TaskPlan> ReplanAsync(LlmTarget target, ReplanRequest request, CancellationToken ct)
    {
        var sb = new StringBuilder();
        sb.AppendLine("A subtask of the plan below FAILED. Produce a REPLACEMENT subgraph for the failed subtask and the subtasks that depended on it.");
        sb.AppendLine();
        sb.AppendLine("Rules:");
        sb.AppendLine("- Do NOT re-do completed subtasks. Replacement subtasks may depend ONLY on the completed subtasks listed below (by key) or on each other. Every other key, including all keys in KEYS ALREADY USED that are not completed, is dead and must never appear in dependsOn.");
        sb.AppendLine("- Criteria describe the content of the output only, never the process or source (\"uses the archive\", \"applies corrections\"), and never demand what the tools cannot take or supply (a departure city, exact dates, a number of options): the output states what differs instead.");
        sb.AppendLine("- Use NEW unique keys (e.g. \"r1\", \"r2\", ...). Never reuse a key listed under KEYS ALREADY USED.");
        sb.AppendLine("- Address the failure reason: split the work differently, change the required competence, or relax the expected output.");
        sb.AppendLine("- If the failure comes from a limitation of the environment that no other plan can remove (something is unavailable or unsupported), do not repeat the same requirement: relax the place, type or other parameters of the expected output and the criteria to the closest result the tools can still deliver, and say so in them. Never replace looked-up data by an estimate or an assumption, and never allow 'estimated' values in criteria.");
        sb.AppendLine("- The replacement must still lead to the final deliverable that the superseded subtasks were supposed to produce.");
        sb.AppendLine("- Replacement subtasks are unconditional (never 'if r1 finds nothing') and only ask for data the listed tools supply: no estimates of local transport, travel times, distances, addresses or opening hours; leave such items out or state in the final result that they were not looked up.");
        sb.AppendLine("- Every replacement subtask needs \"verification\" (1-3 checkable pass/fail criteria that address the failure reason); add \"outputFields\" only for intermediate subtasks whose result is consumed as structured data.");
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
        if (request.Failed.VerificationCriteria.Count > 0)
            sb.AppendLine($"  verification criteria it was checked against: {string.Join(" | ", request.Failed.VerificationCriteria)}");
        sb.AppendLine($"  failure reason: {request.FailureReason}");
        sb.AppendLine();
        sb.AppendLine("SUPERSEDED SUBTASKS (must be replaced, keys unavailable):");
        foreach (var s in request.Superseded)
            sb.AppendLine($"- {s.Key}: {s.Description} (expected: {s.ExpectedOutput})");
        sb.AppendLine();
        sb.AppendLine("KEYS ALREADY USED (including nodes added by earlier re-plans; do not reuse any of them):");
        foreach (string key in ReservedKeys(request))
            sb.AppendLine($"- {key}");
        if (!string.IsNullOrWhiteSpace(request.Feedback))
        {
            sb.AppendLine();
            sb.AppendLine("YOUR PREVIOUS REPLACEMENT WAS REJECTED: " + request.Feedback);
            sb.AppendLine("Dependencies may only name COMPLETED subtasks or other subtasks of this replacement, never a superseded or failed one. Produce a corrected replacement.");
        }
        sb.AppendLine();
        sb.AppendLine("Tools that agents may be equipped with:");
        sb.AppendLine(_plugins.Describe());
        sb.AppendLine();
        sb.AppendLine("""
            JSON schema:
            {
              "rationale": "what changed and why",
              "subtasks": [
                { "key": "r1", "description": "...", "requiredCapabilities": "...", "expectedOutput": "...", "outputFields": [], "verification": ["..."], "dependsOn": ["s1"] }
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
                        OutputFields = [.. request.Failed.OutputFields],
                        Verification = [.. request.Failed.VerificationCriteria],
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
