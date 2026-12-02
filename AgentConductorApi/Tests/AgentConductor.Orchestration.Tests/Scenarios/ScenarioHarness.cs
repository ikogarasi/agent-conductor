using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Requests;
using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;
using AgentConductor.Domain.Interfaces;
using AgentConductor.Infrastructure.Persistence.InMemory;
using AgentConductor.Orchestration.Execution;
using AgentConductor.Orchestration.Factory;
using AgentConductor.Orchestration.Logging;
using AgentConductor.Orchestration.Matching;
using AgentConductor.Orchestration.Planning;
using AgentConductor.Orchestration.Registry;
using AgentConductor.Orchestration.Routing;
using AgentConductor.Orchestration.Strategies;
using AgentConductor.Orchestration.Tools;
using AgentConductor.Orchestration.Verification;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.ChatCompletion;
using NSubstitute;
using AgentDefinition = AgentConductor.Domain.Entities.AgentDefinition;

namespace AgentConductor.Orchestration.Tests.Scenarios;

/// <summary>
/// Wires the REAL Dynamic pipeline (planner, registry, matcher, router, factory, executor, composite verifier,
/// graph, decision log, in-memory persistence). Only the model-facing edges are scripted: <see cref="Llm"/>,
/// <see cref="Invoker"/> and the embedding service.
/// </summary>
public sealed class ScenarioHarness
{
    public const string Fallback = "GeneralAgent";

    public InMemoryOrchestrationStore Store { get; } = new();
    public ScriptedLlm Llm { get; } = new();
    public ScriptedInvoker Invoker { get; } = new();
    public DynamicOrchestrationOptions Options { get; } = new()
    {
        MatchThreshold = 0.75, DedupThreshold = 0.90, MaxDynamicAgentsPerTask = 3,
        MaxRetriesPerSubtask = 1, MaxReplansPerTask = 2, MaxParallelism = 4, MaxSubtasks = 8
    };

    private readonly Dictionary<string, AgentConfig> _configs = new(StringComparer.OrdinalIgnoreCase);

    public AgentConfig Orchestrator { get; }

    public ScenarioHarness(params string[] poolAgents)
    {
        Add("ResearcherAgent", KeywordEmbeddingService.Research, "WebSearch");
        Add("AnalystAgent", KeywordEmbeddingService.Math, "Calculator");
        Add("WriterAgent", KeywordEmbeddingService.Writing);
        Add(Fallback, KeywordEmbeddingService.General);

        Orchestrator = new AgentConfig
        {
            Name = "ScenarioDynamic", Type = AgentType.Dynamic, Vendor = "Test", ModelName = "scripted",
            Agents = poolAgents, FallbackAgent = Fallback
        };
    }

    private void Add(string name, string capabilities, params string[] plugins) =>
        _configs[name] = new AgentConfig
        {
            Name = name, Vendor = "Test", ModelName = "scripted", Instructions = $"You are {name}.",
            Capabilities = capabilities, Type = AgentType.SingleAgent,
            Plugins = plugins.Select(p => new PluginConfig { Name = p }).ToList()
        };

    /// <summary>One orchestration run. Every call builds a fresh registry; the store (and so session agents) persists.</summary>
    public async Task<ScenarioRun> RunAsync(string taskText = "scenario task", string sessionId = "session-1")
    {
        var provider = Substitute.For<IAgentConfigProvider>();
        provider.GetByName(Arg.Any<string>()).Returns(ci => _configs[ci.Arg<string>()]);

        var embeddings = new KeywordEmbeddingService();
        var opts = Microsoft.Extensions.Options.Options.Create(Options);

        var catalog = Substitute.For<IPluginCatalog>();
        string[] tools = ["WebSearch", "Calculator", "WebFetch"];
        catalog.Exists(Arg.Any<string>()).Returns(ci => tools.Contains(ci.Arg<string>(), StringComparer.OrdinalIgnoreCase));
        catalog.GetAll().Returns(tools.Select(t => new PluginDescriptor(t, t)).ToList());
        catalog.Describe().Returns(string.Join("\n", tools.Select(t => $"- {t}: {t}")));

        var registry = new AgentRegistry(provider, new FakeAgentFactory(), embeddings,
            new InMemoryAgentDefinitionRepository(Store), NullLogger<AgentRegistry>.Instance);
        var matcher = new EmbeddingCapabilityMatcher(embeddings, opts);
        var factory = new DynamicAgentFactory(Llm, catalog, embeddings, matcher, new AgentSpecValidator(catalog), opts,
            NullLogger<DynamicAgentFactory>.Instance);
        var router = new DynamicRouter(matcher, factory);
        var planner = new LlmTaskPlanner(Llm, catalog, opts, NullLogger<LlmTaskPlanner>.Instance);
        var executor = new SubtaskExecutor(Invoker, NullLogger<SubtaskExecutor>.Instance);
        var logRepo = new InMemoryOrchestratorLogRepository(Store);

        var strategy = new DynamicOrchestrationStrategy(planner, registry, router, executor,
            new CompositeVerifier(Llm, opts), new OrchestratorLogger(logRepo, NullLogger<OrchestratorLogger>.Instance),
            new InMemoryOrchestrationTaskRepository(Store), Llm, opts, NullLogger<DynamicOrchestrationStrategy>.Instance);

        var history = new ChatHistory();
        history.AddUserMessage(taskText);
        var result = await strategy.ExecuteAsync(new OrchestrationContext(Orchestrator, history, sessionId, null), CancellationToken.None);

        var task = Store.Tasks[result.TaskId!.Value];
        return new ScenarioRun(result, task, await logRepo.GetByTaskAsync(task.Id), registry);
    }

    // ---- plan-building helpers -------------------------------------------------------------------------------

    /// <summary>A planned node. The description carries the key so the scripted invoker can tell nodes apart.</summary>
    public static PlannedSubtask Node(string key, string capabilities, string[]? dependsOn = null,
        string[]? criteria = null, string[]? fields = null) => new()
    {
        Key = key,
        Description = $"Work item {key}",
        RequiredCapabilities = capabilities,
        ExpectedOutput = "text",
        DependsOn = [.. dependsOn ?? []],
        Verification = [.. criteria ?? []],
        OutputFields = [.. fields ?? []]
    };

    public static Func<TaskPlan> Plan(params PlannedSubtask[] nodes) =>
        () => new TaskPlan { Rationale = "scripted plan", Subtasks = [.. nodes] };

    public static AgentSpecification Spec(string role, string capabilities, params string[] tools) => new()
    {
        RoleName = role,
        Capabilities = capabilities,
        Instructions = $"You are {role}. Complete the subtask and state clearly when you cannot.",
        Tools = [.. tools],
        Tags = ["scripted"]
    };

    private sealed class FakeAgentFactory : IAgentFactory
    {
        public Task<ChatCompletionAgent> CreateAgent(AgentCreationRequest request) =>
            Task.FromResult(new ChatCompletionAgent { Name = request.Name, Instructions = request.Instructions });
    }
}

public sealed record ScenarioRun(
    OrchestrationResult Result,
    OrchestrationTask Task,
    IReadOnlyList<OrchestratorLog> Log,
    AgentRegistry Registry)
{
    public int Count(OrchestratorDecisionType type) => Log.Count(l => l.DecisionType == type);

    public Subtask Node(string key) => Task.Subtasks.Single(s => s.Key == key);
}
