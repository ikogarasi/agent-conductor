using System.Text.Json;
using System.Text.RegularExpressions;
using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration.Llm;

namespace AgentConductor.Orchestration.Verification;

/// <summary>
/// Programmatic checks that need no model: empty output, the explicit failure marker agents are told to emit,
/// and presence of required fields when the expected output names them and the output is JSON.
/// </summary>
public sealed partial class DeterministicVerifier : ISubtaskVerifier
{
    public const string FailureMarker = "TASK_FAILED";
    public const string Method = "deterministic";

    public Task<VerificationResult> VerifyAsync(Subtask subtask, string output, LlmTarget target, CancellationToken ct) =>
        Task.FromResult(Verify(subtask, output));

    public static VerificationResult Verify(Subtask subtask, string output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return VerificationResult.Fail(Method, "Agent produced no output.");

        int markerIndex = output.IndexOf(FailureMarker, StringComparison.OrdinalIgnoreCase);
        if (markerIndex >= 0)
        {
            string reason = output[(markerIndex + FailureMarker.Length)..].TrimStart(':', ' ', '-').Trim();
            return VerificationResult.Fail(Method, "Agent reported failure: " + (reason.Length > 0 ? Truncate(reason) : "no reason given."));
        }

        var requiredFields = QuotedFieldRegex().Matches(subtask.ExpectedOutput).Select(m => m.Groups[1].Value).Distinct().ToList();
        if (requiredFields.Count > 0 && TryParseJsonObject(output, out JsonElement obj))
        {
            var missing = requiredFields.Where(f => !obj.TryGetProperty(f, out _)
                && !obj.EnumerateObject().Any(p => p.Name.Equals(f, StringComparison.OrdinalIgnoreCase))).ToList();
            if (missing.Count > 0)
                return VerificationResult.Fail(Method, $"Output JSON is missing required field(s): {string.Join(", ", missing)}.");
        }

        return VerificationResult.Pass(Method);
    }

    private static bool TryParseJsonObject(string text, out JsonElement element)
    {
        element = default;
        string json = SemanticKernelLlmClient.ExtractJson(text);
        if (!json.StartsWith('{')) return false;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            element = doc.RootElement.Clone();
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string Truncate(string s) => s.Length > 300 ? s[..300] + "..." : s;

    [GeneratedRegex("\"([A-Za-z_][A-Za-z0-9_]*)\"")]
    private static partial Regex QuotedFieldRegex();
}
