using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration.Llm;
using Microsoft.Extensions.Options;

namespace AgentConductor.Orchestration.Verification;

/// <summary>
/// Deterministic checks first (cheap, reliable); the LLM judge only runs when enabled and only on outputs that
/// already passed them, so the model is asked solely about what cannot be checked algorithmically.
/// </summary>
public sealed class CompositeVerifier(
    IStructuredLlmClient _llm,
    IOptions<DynamicOrchestrationOptions> _options) : ISubtaskVerifier
{
    private sealed class Judgement
    {
        public bool Passed { get; set; }
        public string Reason { get; set; } = string.Empty;
    }

    public async Task<VerificationResult> VerifyAsync(Subtask subtask, string output, LlmTarget target, CancellationToken ct)
    {
        VerificationResult deterministic = DeterministicVerifier.Verify(subtask, output);
        if (!deterministic.Passed || !_options.Value.Verification.UseLlmJudge)
            return deterministic;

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
            return VerificationResult.Pass("llm-judge", "Judge response unusable; deterministic checks passed.");

        return judgement.Passed
            ? VerificationResult.Pass("llm-judge", judgement.Reason)
            : VerificationResult.Fail("llm-judge", judgement.Reason);
    }
}
