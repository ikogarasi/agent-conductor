using System.Numerics.Tensors;
using System.Text.RegularExpressions;
using AgentConductor.Application.Interfaces;

namespace AgentConductor.Orchestration.Embeddings;

/// <summary>
/// Dependency-free fallback embedding: feature hashing of lower-cased word unigrams and bigrams into a fixed-size
/// L2-normalised vector. Far weaker than a neural embedding model, but deterministic, offline and good enough
/// for tests and for demos where no embedding provider is configured.
/// </summary>
public sealed partial class LocalHashEmbeddingService : IEmbeddingService
{
    public const int Dimensions = 512;

    public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) =>
        Task.FromResult(Embed(text));

    public Task<IReadOnlyList<float[]>> EmbedManyAsync(IReadOnlyList<string> texts, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<float[]>>(texts.Select(Embed).ToList());

    public static float[] Embed(string text)
    {
        var vector = new float[Dimensions];
        var tokens = TokenRegex().Matches(text.ToLowerInvariant()).Select(m => m.Value).ToList();

        for (int i = 0; i < tokens.Count; i++)
        {
            Add(vector, tokens[i], 1f);
            if (i + 1 < tokens.Count)
                Add(vector, tokens[i] + " " + tokens[i + 1], 0.5f);
        }

        float norm = TensorPrimitives.Norm(vector);
        if (norm > 0)
            TensorPrimitives.Divide(vector, norm, vector);

        return vector;
    }

    private static void Add(float[] vector, string feature, float weight)
    {
        int hash = StableHash(feature);
        int index = (hash & int.MaxValue) % Dimensions;
        float sign = (hash & 1) == 0 ? 1f : -1f;
        vector[index] += sign * weight;
    }

    // string.GetHashCode is randomised per process; embeddings must be stable across runs to be stored.
    private static int StableHash(string s)
    {
        unchecked
        {
            int hash = 23;
            foreach (char c in s)
                hash = hash * 31 + c;
            return hash;
        }
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex TokenRegex();
}
