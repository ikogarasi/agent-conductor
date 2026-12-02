using System.Text.Json;
using System.Text.RegularExpressions;
using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration.Llm;

namespace AgentConductor.Orchestration.Verification;

/// <summary>
/// Programmatic checks that need no model: empty output, the explicit failure marker agents are told to emit,
/// and presence of the planner-declared output fields (or, for plans without them, field names quoted in the
/// expected output when the output is JSON).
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

        // Declared by the planner: the node must return a JSON object with these keys, none of them empty.
        if (subtask.OutputFields.Count > 0)
        {
            // One record (object) or several records (array of objects); an empty array is a legitimate "nothing found".
            // A field counts as delivered when at least one record carries it: a list may end with a note or a partial entry.
            if (!TryParseJsonRecords(output, out List<JsonElement> records))
                return VerificationResult.Fail(Method, $"Output must be a JSON object (or an array of objects) with the fields: {string.Join(", ", subtask.OutputFields)}.");

            var absent = subtask.OutputFields
                .Where(f => records.All(r => IsMissingOrEmpty(r, f)))
                .ToList();
            return absent.Count > 0
                ? VerificationResult.Fail(Method, $"Output JSON is missing or empty for declared field(s): {string.Join(", ", absent)}.")
                : VerificationResult.Pass(Method);
        }

        // Fallback for plans without declared fields: field names quoted in the free-text expected output.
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

    private static bool IsMissingOrEmpty(JsonElement obj, string field)
    {
        foreach (JsonProperty property in obj.EnumerateObject())
        {
            if (!property.Name.Equals(field, StringComparison.OrdinalIgnoreCase))
                continue;

            return property.Value.ValueKind switch
            {
                JsonValueKind.Null or JsonValueKind.Undefined => true,
                JsonValueKind.String => string.IsNullOrWhiteSpace(property.Value.GetString()),
                JsonValueKind.Array => property.Value.GetArrayLength() == 0,
                JsonValueKind.Object => !property.Value.EnumerateObject().Any(),
                _ => false
            };
        }

        return true;
    }

    private static bool TryParseJsonRecords(string text, out List<JsonElement> records)
    {
        records = [];
        string json = SemanticKernelLlmClient.ExtractJson(text);
        if (!json.StartsWith('{') && !json.StartsWith('[')) return false;

        try
        {
            using var doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                records.Add(root.Clone());
                return true;
            }
            if (root.ValueKind != JsonValueKind.Array) return false;
            foreach (JsonElement item in root.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) return false;
                records.Add(item.Clone());
            }
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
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
