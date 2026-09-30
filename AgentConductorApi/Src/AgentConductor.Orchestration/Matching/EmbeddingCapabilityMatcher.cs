using System.Numerics.Tensors;
using AgentConductor.Application.Interfaces;
using AgentConductor.Domain.Entities;
using Microsoft.Extensions.Options;

namespace AgentConductor.Orchestration.Matching;

/// <summary>
/// Nearest-neighbour search over capability embeddings using SIMD cosine similarity
/// (System.Numerics.Tensors); no external vector store is needed at this scale.
/// </summary>
public sealed class EmbeddingCapabilityMatcher(
    IEmbeddingService _embeddings,
    IOptions<DynamicOrchestrationOptions> _options) : IAgentCapabilityMatcher
{
    public async Task<MatchResult> MatchAsync(Subtask subtask, IReadOnlyList<AgentDefinition> candidates, CancellationToken ct)
    {
        double threshold = _options.Value.MatchThreshold;
        if (candidates.Count == 0)
            return new MatchResult(null, 0, threshold, []);

        float[] query = await _embeddings.EmbedAsync(RequirementText(subtask), ct);

        var ranked = candidates
            .Select(a => new AgentMatch(a, Similarity(query, a.Embedding)))
            .OrderByDescending(m => m.Score)
            .ToList();

        AgentMatch top = ranked[0];
        return new MatchResult(top.Score >= threshold ? top.Agent : null, top.Score, threshold, ranked);
    }

    public double Similarity(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        if (a.Length == 0 || a.Length != b.Length)
            return 0;

        float similarity = TensorPrimitives.CosineSimilarity(a, b);
        return float.IsNaN(similarity) ? 0 : similarity;
    }

    /// <summary>What is embedded for a subtask: the required competence first, the concrete task as context.</summary>
    public static string RequirementText(Subtask subtask) =>
        string.IsNullOrWhiteSpace(subtask.RequiredCapabilities)
            ? subtask.Description
            : $"{subtask.RequiredCapabilities}\nTask: {subtask.Description}";
}
