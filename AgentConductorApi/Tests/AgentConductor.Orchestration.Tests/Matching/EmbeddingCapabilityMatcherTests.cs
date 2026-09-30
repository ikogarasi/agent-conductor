using AgentConductor.Application.Interfaces;
using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration;
using AgentConductor.Orchestration.Matching;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace AgentConductor.Orchestration.Tests.Matching;

public class EmbeddingCapabilityMatcherTests
{
    private static EmbeddingCapabilityMatcher Create(IEmbeddingService embeddings, double threshold = 0.75) =>
        new(embeddings, Options.Create(new DynamicOrchestrationOptions { MatchThreshold = threshold }));

    private static AgentDefinition Agent(string name, params float[] embedding) =>
        new() { Name = name, Capabilities = name, Embedding = embedding };

    [Fact]
    public async Task MatchAsync_ReturnsHighestScoringAgentAboveThreshold()
    {
        var embeddings = Substitute.For<IEmbeddingService>();
        embeddings.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([1f, 0f, 0f]);
        var matcher = Create(embeddings);

        var exact = Agent("exact", 1f, 0f, 0f);
        var close = Agent("close", 0.9f, 0.1f, 0f);
        var far = Agent("far", 0f, 1f, 0f);

        var result = await matcher.MatchAsync(new Subtask { RequiredCapabilities = "x" }, [far, close, exact], CancellationToken.None);

        Assert.True(result.Found);
        Assert.Same(exact, result.Best);
        Assert.Equal(1.0, result.BestScore, 3);
        Assert.Equal(["exact", "close", "far"], result.Ranked.Select(r => r.Agent.Name));
    }

    [Fact]
    public async Task MatchAsync_ReturnsNotFoundBelowThreshold_WithRankingPreserved()
    {
        var embeddings = Substitute.For<IEmbeddingService>();
        embeddings.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([1f, 0f]);
        var matcher = Create(embeddings, threshold: 0.9);

        var weak = Agent("weak", 0.6f, 0.8f);

        var result = await matcher.MatchAsync(new Subtask { RequiredCapabilities = "x" }, [weak], CancellationToken.None);

        Assert.False(result.Found);
        Assert.Null(result.Best);
        Assert.Equal(0.6, result.BestScore, 3);
        Assert.Equal(0.9, result.Threshold);
        Assert.Single(result.Ranked);
    }

    [Fact]
    public async Task MatchAsync_EmptyPool_IsNotFoundWithoutEmbeddingCall()
    {
        var embeddings = Substitute.For<IEmbeddingService>();
        var matcher = Create(embeddings);

        var result = await matcher.MatchAsync(new Subtask(), [], CancellationToken.None);

        Assert.False(result.Found);
        await embeddings.DidNotReceive().EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Similarity_DimensionMismatchOrEmpty_IsZero()
    {
        var matcher = Create(Substitute.For<IEmbeddingService>());

        Assert.Equal(0, matcher.Similarity([1f, 0f], [1f]));
        Assert.Equal(0, matcher.Similarity([], []));
    }

    [Fact]
    public void RequirementText_PrefersCapabilitiesThenDescription()
    {
        Assert.Equal("desc", EmbeddingCapabilityMatcher.RequirementText(new Subtask { Description = "desc" }));
        Assert.StartsWith("cap", EmbeddingCapabilityMatcher.RequirementText(new Subtask { Description = "desc", RequiredCapabilities = "cap" }));
    }
}
