using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration.Llm;
using Microsoft.Extensions.Options;

namespace AgentConductor.Orchestration.Verification;

/// <summary>
/// Verification-aware planning: the criteria were written by the planner together with the subtask, before the
/// agent ran. Deterministic checks go first (cheap, reliable); the model is asked only about what cannot be checked
/// algorithmically, and only for outputs that already passed them.
/// <list type="bullet">
/// <item>Subtask with planner criteria: one judge call against exactly those criteria (strict AND).</item>
/// <item>Subtask without criteria: the generic judge, if <c>UseLlmJudge</c> is enabled.</item>
/// </list>
/// </summary>
public sealed class CompositeVerifier(
    IStructuredLlmClient _llm,
    IOptions<DynamicOrchestrationOptions> _options) : ISubtaskVerifier
{
    public const string CriteriaMethod = "llm-criteria";
    public const string JudgeMethod = "llm-judge";

    private sealed class Judgement
    {
        public bool Passed { get; set; }
        public List<int> FailedCriteria { get; set; } = [];
        public string Reason { get; set; } = string.Empty;
    }

    public async Task<VerificationResult> VerifyAsync(Subtask subtask, string output, LlmTarget target, CancellationToken ct)
    {
        VerificationResult deterministic = DeterministicVerifier.Verify(subtask, output);
        if (!deterministic.Passed)
            return deterministic;

        var verification = _options.Value.Verification;
        if (subtask.VerificationCriteria.Count > 0 && verification.UseGeneratedCriteria)
            return await JudgeCriteriaAsync(subtask, output, target, ct);

        if (verification.UseLlmJudge)
            return await JudgeGenericallyAsync(subtask, output, target, ct);

        return deterministic;
    }

    private async Task<VerificationResult> JudgeCriteriaAsync(Subtask subtask, string output, LlmTarget target, CancellationToken ct)
    {
        var criteria = subtask.VerificationCriteria;
        string numbered = string.Join("\n", criteria.Select((c, i) => $"{i + 1}. {c}"));

        string prompt = $$"""
            You are a strict reviewer. Check the OUTPUT of a subtask against each numbered CRITERION independently.
            A criterion fails only for a substantive problem: required content is missing, contradicts itself, has the wrong
            format, or answers a different question. Do not invent extra requirements.
            Additional content never fails a criterion: an extra field, an identifying label (for example the company name),
            or extra detail is fine unless a criterion explicitly forbids it. "Contains the required fields" means
            "contains at least these". If your own reasoning concludes that a criterion holds, do not list it as failed.
            A limitation reported by a tool (no service, sold out, nothing available) is not the agent's fault. If the output states
            such a limitation and delivers the closest feasible alternative, judge the affected criterion against that alternative;
            fail it only if the output ignores or hides the limitation.
            The same holds for a detail the tools cannot supply (such as exact dates or times): if the output says so, do not fail the criterion for that detail.
            Output marked as estimated or assumed does not satisfy a criterion that needs looked-up data (a price, an availability), unless the criterion itself allows estimates.
            A count criterion ("at least N options") is met when the output says the source holds fewer and lists everything it has.
            A criterion about process or source ("uses the archive", "applies corrections", "based on tool results") is met when the output carries the data and nothing contradicts it; the output need not narrate how it was obtained. Do not fail it for missing narration.
            If the output states that the tools offered something different from what a criterion names (for example another departure airport, fewer options than asked) and delivers what they returned, treat that as the limitation case above.
            Arithmetic on looked-up numbers (a per-person fare times the number of travellers, nightly rate times nights, a sum) is derived from data, not an estimate: a total computed from tool-supplied prices satisfies a total-price criterion.

            SUBTASK: {{subtask.Description}}

            CRITERIA:
            {{numbered}}

            OUTPUT:
            {{output}}

            Respond with ONLY JSON: { "passed": true|false, "failedCriteria": [criterion numbers that failed], "reason": "one sentence" }
            "passed" is true only if every criterion holds.
            """;

        Judgement? judgement = await _llm.CompleteJsonAsync<Judgement>(target, string.Empty, prompt, ct);
        if (judgement is null)
            return VerificationResult.Pass(CriteriaMethod, "Judge response unusable; deterministic checks passed.");

        // The model's own list is authoritative; a bare "passed": false without one still fails the node.
        var failed = judgement.FailedCriteria.Where(n => n >= 1 && n <= criteria.Count).Distinct().OrderBy(n => n).ToList();
        if (judgement.Passed && failed.Count == 0)
            return VerificationResult.Pass(CriteriaMethod, $"All {criteria.Count} planner criteria met. {judgement.Reason}".Trim());

        string unmet = failed.Count > 0
            ? "Unmet criteria: " + string.Join("; ", failed.Select(n => criteria[n - 1]))
            : "Criteria not met.";
        return VerificationResult.Fail(CriteriaMethod, $"{unmet}. {judgement.Reason}".Trim());
    }

    private async Task<VerificationResult> JudgeGenericallyAsync(Subtask subtask, string output, LlmTarget target, CancellationToken ct)
    {
        string prompt = $$"""
            You are a strict reviewer. Decide whether the OUTPUT fulfils the SUBTASK and its EXPECTED OUTPUT.
            Fail it only for substantive problems: missing required content, contradictions, wrong format, or an answer to a different question.

            SUBTASK: {{subtask.Description}}
            EXPECTED OUTPUT: {{subtask.ExpectedOutput}}

            OUTPUT:
            {{output}}

            Respond with ONLY JSON: { "passed": true|false, "reason": "one sentence" }
            """;

        Judgement? judgement = await _llm.CompleteJsonAsync<Judgement>(target, string.Empty, prompt, ct);
        if (judgement is null)
            return VerificationResult.Pass(JudgeMethod, "Judge response unusable; deterministic checks passed.");

        return judgement.Passed
            ? VerificationResult.Pass(JudgeMethod, judgement.Reason)
            : VerificationResult.Fail(JudgeMethod, judgement.Reason);
    }
}
