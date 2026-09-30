using System.Numerics.Tensors;
using AgentConductor.Orchestration.Embeddings;

namespace AgentConductor.Orchestration.Tests.Embeddings;

public class LocalHashEmbeddingServiceTests
{
    [Fact]
    public void Embed_IsDeterministicAndNormalised()
    {
        var a = LocalHashEmbeddingService.Embed("security analyst reviewing incident logs");
        var b = LocalHashEmbeddingService.Embed("security analyst reviewing incident logs");

        Assert.Equal(a, b);
        Assert.Equal(1f, TensorPrimitives.Norm(a), 3);
    }

    [Fact]
    public void Embed_RelatedTextsScoreHigherThanUnrelated()
    {
        var query = LocalHashEmbeddingService.Embed("analyse security incident logs and identify threats");
        var related = LocalHashEmbeddingService.Embed("security analyst: reviews incident logs, identifies threats");
        var unrelated = LocalHashEmbeddingService.Embed("plan a three day trip to Rome with hotel bookings");

        float relatedScore = TensorPrimitives.CosineSimilarity(query, related);
        float unrelatedScore = TensorPrimitives.CosineSimilarity(query, unrelated);

        Assert.True(relatedScore > unrelatedScore, $"{relatedScore} <= {unrelatedScore}");
    }
}
