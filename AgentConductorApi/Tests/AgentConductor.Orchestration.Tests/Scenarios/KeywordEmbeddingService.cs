using AgentConductor.Application.Interfaces;

namespace AgentConductor.Orchestration.Tests.Scenarios;

/// <summary>
/// Deterministic topic embedding: one axis per competence area, value = number of keyword hits. Texts about the same
/// area have cosine 1, texts about different areas 0, so matcher and dedup thresholds are crossed on purpose, not by
/// accident of a hash. A text without any keyword embeds to the zero vector (similarity 0).
/// </summary>
public sealed class KeywordEmbeddingService : IEmbeddingService
{
    private static readonly string[][] Axes =
    [
        ["legal", "contract", "regulat", "compliance"],      // 0 legal
        ["research", "literature"],                          // 1 research
        ["calculat", "arithmetic", "numeric"],               // 2 math
        ["write", "draft", "report", "summar"],              // 3 writing
        ["financ", "budget", "cost"],                        // 4 finance
        ["general", "assistant", "end to end"],              // 5 general purpose
    ];

    public const string Legal = "Legal contract review and regulatory compliance.";
    public const string Research = "Literature research and source gathering.";
    public const string Calc = "Numeric calculation and arithmetic.";
    public const string Writing = "Write and draft a report summarising findings.";
    public const string Finance = "Financial budget and cost analysis.";
    public const string General = "General-purpose assistant able to complete any task end to end.";

    public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Embed(text));

    public Task<IReadOnlyList<float[]>> EmbedManyAsync(IReadOnlyList<string> texts, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<float[]>>(texts.Select(Embed).ToList());

    public static float[] Embed(string text)
    {
        string t = text.ToLowerInvariant();
        var v = new float[Axes.Length];
        for (int i = 0; i < Axes.Length; i++)
            foreach (string keyword in Axes[i])
                for (int at = t.IndexOf(keyword, StringComparison.Ordinal); at >= 0; at = t.IndexOf(keyword, at + keyword.Length, StringComparison.Ordinal))
                    v[i]++;
        return v;
    }
}
