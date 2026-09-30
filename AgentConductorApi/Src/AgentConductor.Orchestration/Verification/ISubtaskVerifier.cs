using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration.Llm;

namespace AgentConductor.Orchestration.Verification;

public sealed record VerificationResult(bool Passed, string Reason, string Method)
{
    public static VerificationResult Pass(string method, string reason = "Output accepted.") => new(true, reason, method);
    public static VerificationResult Fail(string method, string reason) => new(false, reason, method);
}

/// <summary>
/// The Verify stage of Plan-Execute-Verify-Replan: a mandatory, structurally separate check after every node,
/// as opposed to hoping an agent volunteers that something went wrong.
/// </summary>
public interface ISubtaskVerifier
{
    Task<VerificationResult> VerifyAsync(Subtask subtask, string output, LlmTarget target, CancellationToken ct);
}
