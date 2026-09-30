namespace AgentConductor.Application.Interfaces;

/// <summary>Turns text into a dense vector so competences can be compared by cosine similarity.</summary>
public interface IEmbeddingService
{
    Task<float[]> EmbedAsync(string text, CancellationToken ct = default);

    Task<IReadOnlyList<float[]>> EmbedManyAsync(IReadOnlyList<string> texts, CancellationToken ct = default);
}
