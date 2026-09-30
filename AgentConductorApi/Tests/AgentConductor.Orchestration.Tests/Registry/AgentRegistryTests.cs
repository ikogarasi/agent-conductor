using AgentConductor.Application.Interfaces;
using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;
using AgentConductor.Domain.Interfaces;
using AgentConductor.Orchestration.Embeddings;
using AgentConductor.Orchestration.Registry;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AgentConductor.Orchestration.Tests.Registry;

public class AgentRegistryTests
{
    private static AgentConfig Config(string name, string capabilities = "", params string[] plugins) => new()
    {
        Name = name,
        Vendor = "OpenAI",
        ModelName = "gpt",
        Instructions = $"You are {name}.",
        Capabilities = capabilities,
        Type = AgentType.SingleAgent,
        Plugins = plugins.Select(p => new PluginConfig { Name = p }).ToList()
    };

    private static (AgentRegistry Registry, IAgentDefinitionRepository Repo) Create(params AgentConfig[] configs)
    {
        var provider = Substitute.For<IAgentConfigProvider>();
        foreach (var c in configs)
            provider.GetByName(c.Name).Returns(c);

        var repo = Substitute.For<IAgentDefinitionRepository>();
        repo.GetDynamicBySessionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new List<AgentDefinition>());

        var registry = new AgentRegistry(
            provider,
            Substitute.For<IAgentFactory>(),
            new LocalHashEmbeddingService(),
            repo,
            NullLogger<AgentRegistry>.Instance);
        return (registry, repo);
    }

    [Fact]
    public async Task InitializeAsync_SeedsStaticAgentsAndFallback_WithEmbeddings()
    {
        var (registry, _) = Create(Config("Researcher", "web research", "WebSearch"), Config("General"));
        var orchestrator = new AgentConfig { Agents = ["Researcher"], FallbackAgent = "General" };

        await registry.InitializeAsync(orchestrator, "session", CancellationToken.None);

        Assert.Equal(["Researcher", "General"], registry.Agents.Select(a => a.Name));
        Assert.All(registry.Agents, a => Assert.Equal(LocalHashEmbeddingService.Dimensions, a.Embedding.Length));
        Assert.Equal("web research", registry.FindByName("researcher")!.Capabilities);
        Assert.Equal(["WebSearch"], registry.FindByName("Researcher")!.ToolSet);
        Assert.Equal("You are General.", registry.FindByName("General")!.Capabilities);
    }

    [Fact]
    public async Task InitializeAsync_LoadsSessionDynamicAgents()
    {
        var (registry, repo) = Create(Config("Researcher"));
        repo.GetDynamicBySessionAsync("s1", Arg.Any<CancellationToken>())
            .Returns(new List<AgentDefinition> { new() { Name = "LegalAgent", IsDynamicallyCreated = true, Capabilities = "law" } });

        await registry.InitializeAsync(new AgentConfig { Agents = ["Researcher"] }, "s1", CancellationToken.None);

        var legal = registry.FindByName("LegalAgent");
        Assert.NotNull(legal);
        Assert.NotEmpty(legal.Embedding);
        Assert.Equal(0, registry.DynamicAgentsCreatedThisRun);
    }

    [Fact]
    public async Task RegisterAsync_DynamicAgent_PersistsAndCountsTowardsBudget()
    {
        var (registry, repo) = Create();
        var def = new AgentDefinition { Name = "New", Capabilities = "x", IsDynamicallyCreated = true };

        await registry.RegisterAsync(def, CancellationToken.None);

        await repo.Received(1).AddAsync(def, Arg.Any<CancellationToken>());
        Assert.NotEmpty(def.Embedding);
        Assert.Equal(1, registry.DynamicAgentsCreatedThisRun);
        Assert.Contains(def, registry.Agents);
    }

    [Fact]
    public async Task UpdateAsync_ReembedsAndPersists()
    {
        var (registry, repo) = Create();
        var def = new AgentDefinition { Name = "New", Capabilities = "x", IsDynamicallyCreated = true };
        await registry.RegisterAsync(def, CancellationToken.None);
        var before = def.Embedding;

        def.Capabilities = "x and also y";
        await registry.UpdateAsync(def, CancellationToken.None);

        Assert.NotEqual(before, def.Embedding);
        await repo.Received(1).UpdateAsync(def, Arg.Any<CancellationToken>());
    }
}
