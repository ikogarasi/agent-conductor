using AgentConductor.Application.Interfaces;
using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration;
using AgentConductor.Orchestration.Factory;
using AgentConductor.Orchestration.Llm;
using AgentConductor.Orchestration.Matching;
using AgentConductor.Orchestration.Registry;
using AgentConductor.Orchestration.Tools;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace AgentConductor.Orchestration.Tests.Factory;

public class DynamicAgentFactoryTests
{
    private static readonly LlmTarget Target = new("OpenAI", "gpt");

    private sealed class Harness
    {
        public IStructuredLlmClient Llm = Substitute.For<IStructuredLlmClient>();
        public IEmbeddingService Embeddings = Substitute.For<IEmbeddingService>();
        public IAgentRegistry Registry = Substitute.For<IAgentRegistry>();
        public List<AgentDefinition> Pool = [];
        public DynamicOrchestrationOptions Options = new() { MaxDynamicAgentsPerTask = 3, DedupThreshold = 0.9, MatchThreshold = 0.75 };
        public AgentConfig Orchestrator = new() { Name = "Dyn", Vendor = "OpenAI", ModelName = "gpt", FallbackAgent = "General" };

        public Harness()
        {
            Registry.Agents.Returns(_ => Pool.ToList());
            Registry.FindByName(Arg.Any<string>()).Returns(ci => Pool.FirstOrDefault(a => a.Name.Equals(ci.Arg<string>(), StringComparison.OrdinalIgnoreCase)));
            Registry.RegisterAsync(Arg.Any<AgentDefinition>(), Arg.Any<CancellationToken>())
                .Returns(ci => { Pool.Add(ci.Arg<AgentDefinition>()); return ci.Arg<AgentDefinition>(); });
            Embeddings.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([1f, 0f]);
        }

        public DynamicAgentFactory Build()
        {
            var catalog = Substitute.For<IPluginCatalog>();
            catalog.Exists(Arg.Any<string>()).Returns(ci => ci.Arg<string>() == "WebSearch");
            catalog.GetAll().Returns([new PluginDescriptor("WebSearch", "search")]);
            catalog.Describe().Returns("- WebSearch: search");

            var matcher = new EmbeddingCapabilityMatcher(Embeddings, Microsoft.Extensions.Options.Options.Create(Options));
            return new DynamicAgentFactory(Llm, catalog, Embeddings, matcher, new AgentSpecValidator(catalog),
                Microsoft.Extensions.Options.Options.Create(Options), NullLogger<DynamicAgentFactory>.Instance);
        }

        public DynamicAgentRequest Request(MatchResult? prior = null) =>
            new(Target, Orchestrator, new Subtask { Key = "s1", Description = "review contract", RequiredCapabilities = "legal" }, "sess", Registry, prior);

        public void LlmReturns(params AgentSpecification?[] specs)
        {
            var queue = new Queue<AgentSpecification?>(specs);
            Llm.CompleteJsonAsync<AgentSpecification>(Target, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(_ => queue.Count > 0 ? queue.Dequeue() : null);
        }
    }

    private static AgentSpecification ValidSpec(string name = "LegalAdvisorAgent") => new()
    {
        RoleName = name,
        Capabilities = "Reviews contracts and explains regulatory obligations in fintech.",
        Instructions = "You are a legal advisor. Analyse the input and return a structured assessment.",
        Tools = ["WebSearch"],
        Tags = ["legal"]
    };

    [Fact]
    public async Task Creates_RegistersNewDynamicAgent_WhenNoTwin()
    {
        var h = new Harness();
        h.Pool.Add(new AgentDefinition { Name = "Researcher", Embedding = [0f, 1f] });
        h.LlmReturns(ValidSpec());

        var result = await h.Build().TryCreateAsync(h.Request(), CancellationToken.None);

        Assert.Equal(FactoryOutcome.Created, result.Outcome);
        Assert.NotNull(result.Agent);
        Assert.True(result.Agent.IsDynamicallyCreated);
        Assert.Equal("sess", result.Agent.SessionId);
        Assert.Equal(["WebSearch"], result.Agent.ToolSet);
        Assert.Equal("OpenAI", result.Agent.Vendor);
        await h.Registry.Received(1).RegisterAsync(result.Agent, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Deduplicates_ExtendsExistingAgent_WhenSimilarityAboveThreshold()
    {
        var h = new Harness();
        var twin = new AgentDefinition { Name = "ComplianceAgent", Capabilities = "Compliance reviews.", Instructions = "Base.", Embedding = [1f, 0f], ToolSet = [] };
        h.Pool.Add(twin);
        h.LlmReturns(ValidSpec());

        var result = await h.Build().TryCreateAsync(h.Request(), CancellationToken.None);

        Assert.Equal(FactoryOutcome.Deduplicated, result.Outcome);
        Assert.Same(twin, result.Agent);
        Assert.Contains("Also:", twin.Capabilities);
        Assert.Contains("Additional responsibility", twin.Instructions);
        Assert.Equal(["WebSearch"], twin.ToolSet);
        await h.Registry.Received(1).UpdateAsync(twin, Arg.Any<CancellationToken>());
        await h.Registry.DidNotReceive().RegisterAsync(Arg.Any<AgentDefinition>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LimitReached_RoutesToFallback_WithoutCallingLlm()
    {
        var h = new Harness();
        var general = new AgentDefinition { Name = "General", Embedding = [0f, 1f] };
        h.Pool.Add(general);
        h.Registry.DynamicAgentsCreatedThisRun.Returns(3);

        var result = await h.Build().TryCreateAsync(h.Request(), CancellationToken.None);

        Assert.Equal(FactoryOutcome.LimitReached, result.Outcome);
        Assert.Same(general, result.Agent);
        await h.Llm.DidNotReceive().CompleteJsonAsync<AgentSpecification>(Arg.Any<LlmTarget>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task InvalidSpec_RegeneratesOnlyOnce_ThenRepairs()
    {
        var h = new Harness();
        h.Pool.Add(new AgentDefinition { Name = "Researcher", Embedding = [0f, 1f] });
        var bad = ValidSpec("bad name");
        var stillBad = ValidSpec("still bad");
        stillBad.Tools = ["Unknown"];
        h.LlmReturns(bad, stillBad);

        var result = await h.Build().TryCreateAsync(h.Request(), CancellationToken.None);

        Assert.Equal(FactoryOutcome.Created, result.Outcome);
        Assert.Equal("StillBad", result.Agent!.Name);
        Assert.Empty(result.Agent.ToolSet);
        await h.Llm.Received(2).CompleteJsonAsync<AgentSpecification>(Target, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UnusableSpec_FallsBackToConfiguredAgent()
    {
        var h = new Harness();
        var general = new AgentDefinition { Name = "General", Embedding = [0f, 1f] };
        h.Pool.Add(general);
        h.LlmReturns(new AgentSpecification { RoleName = "X", Capabilities = "", Instructions = "" }, null);

        var result = await h.Build().TryCreateAsync(h.Request(), CancellationToken.None);

        Assert.Equal(FactoryOutcome.LimitReached, result.Outcome);
        Assert.Same(general, result.Agent);
        Assert.Contains("verification", result.Rationale);
    }

    [Fact]
    public async Task NoFallbackConfigured_UsesNearestFromPriorMatch_OrFails()
    {
        var h = new Harness();
        h.Orchestrator.FallbackAgent = "";
        h.Registry.DynamicAgentsCreatedThisRun.Returns(3);
        var nearest = new AgentDefinition { Name = "Nearest" };
        var prior = new MatchResult(null, 0.4, 0.75, [new AgentMatch(nearest, 0.4)]);

        var withPrior = await h.Build().TryCreateAsync(h.Request(prior), CancellationToken.None);
        Assert.Equal(FactoryOutcome.LimitReached, withPrior.Outcome);
        Assert.Same(nearest, withPrior.Agent);

        var withoutPrior = await h.Build().TryCreateAsync(h.Request(), CancellationToken.None);
        Assert.Equal(FactoryOutcome.Failed, withoutPrior.Outcome);
        Assert.Null(withoutPrior.Agent);
    }
}
