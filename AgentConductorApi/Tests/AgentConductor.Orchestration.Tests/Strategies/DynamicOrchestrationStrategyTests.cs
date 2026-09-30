using System.Collections.Concurrent;
using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;
using AgentConductor.Infrastructure.Persistence.InMemory;
using AgentConductor.Orchestration;
using AgentConductor.Orchestration.Execution;
using AgentConductor.Orchestration.Llm;
using AgentConductor.Orchestration.Logging;
using AgentConductor.Orchestration.Matching;
using AgentConductor.Orchestration.Planning;
using AgentConductor.Orchestration.Registry;
using AgentConductor.Orchestration.Routing;
using AgentConductor.Orchestration.Strategies;
using AgentConductor.Orchestration.Verification;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.SemanticKernel.ChatCompletion;
using NSubstitute;
using AgentDefinition = AgentConductor.Domain.Entities.AgentDefinition;

namespace AgentConductor.Orchestration.Tests.Strategies;

public class DynamicOrchestrationStrategyTests
{
    private sealed class Harness
    {
        public InMemoryOrchestrationStore Store { get; } = new();
        public ITaskPlanner Planner { get; } = Substitute.For<ITaskPlanner>();
        public IAgentRegistry Registry { get; } = Substitute.For<IAgentRegistry>();
        public IDynamicRouter Router { get; } = Substitute.For<IDynamicRouter>();
        public ISubtaskExecutor Executor { get; } = Substitute.For<ISubtaskExecutor>();
        public IStructuredLlmClient Llm { get; } = Substitute.For<IStructuredLlmClient>();
        public DynamicOrchestrationOptions Options { get; } = new() { MaxRetriesPerSubtask = 1, MaxReplansPerTask = 2, MaxParallelism = 4 };
        public ConcurrentBag<(string Key, DateTime Start, DateTime End)> Executions { get; } = [];
        public AgentDefinition Worker { get; } = new() { Name = "Worker", Capabilities = "anything" };

        /// <summary>Output per subtask key; a queue lets a key fail first and succeed later.</summary>
        public Dictionary<string, Queue<string>> Script { get; } = new();

        public Harness()
        {
            Registry.Agents.Returns(new List<AgentDefinition> { Worker });
            Router.RouteAsync(Arg.Any<RoutingRequest>(), Arg.Any<CancellationToken>())
                .Returns(ci => new RoutingDecision(Worker, "matched", new MatchResult(Worker, 0.9f, 0.75f, []), null));
            Executor.ExecuteAsync(Arg.Any<SubtaskExecutionRequest>(), Arg.Any<CancellationToken>())
                .Returns(async ci =>
                {
                    var req = ci.Arg<SubtaskExecutionRequest>();
                    var start = DateTime.UtcNow;
                    await Task.Delay(60);
                    Executions.Add((req.Subtask.Key, start, DateTime.UtcNow));
                    string output = Script.TryGetValue(req.Subtask.Key, out var q) && q.Count > 0 ? q.Dequeue() : $"out:{req.Subtask.Key}";
                    return new ExecutionStep { SubtaskId = req.Subtask.Id, AgentName = req.Agent.Name, Input = "in", Output = output, Success = true };
                });
            Llm.CompleteTextAsync(Arg.Any<LlmTarget>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns("aggregated");
        }

        public void Plan(params PlannedSubtask[] subtasks) =>
            Planner.PlanAsync(Arg.Any<LlmTarget>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(new TaskPlan { Rationale = "plan", Subtasks = [.. subtasks] });

        public void Replan(params PlannedSubtask[] subtasks) =>
            Planner.ReplanAsync(Arg.Any<LlmTarget>(), Arg.Any<ReplanRequest>(), Arg.Any<CancellationToken>())
                .Returns(new TaskPlan { Rationale = "replan", Subtasks = [.. subtasks] });

        public DynamicOrchestrationStrategy Build() => new(
            Planner, Registry, Router, Executor, new DeterministicVerifier(),
            new OrchestratorLogger(new InMemoryOrchestratorLogRepository(Store), NullLogger<OrchestratorLogger>.Instance),
            new InMemoryOrchestrationTaskRepository(Store), Llm, Microsoft.Extensions.Options.Options.Create(Options),
            NullLogger<DynamicOrchestrationStrategy>.Instance);

        public async Task<(OrchestrationResult Result, OrchestrationTask Task, IReadOnlyList<OrchestratorLog> Log)> RunAsync()
        {
            var config = new AgentConfig { Name = "Orch", Type = AgentType.Dynamic, Vendor = "OpenAI", ModelName = "gpt" };
            var history = new ChatHistory();
            history.AddUserMessage("do the thing");
            var result = await Build().ExecuteAsync(new OrchestrationContext(config, history, "session", null), CancellationToken.None);
            var task = Store.Tasks[result.TaskId!.Value];
            var log = await new InMemoryOrchestratorLogRepository(Store).GetByTaskAsync(task.Id);
            return (result, task, log);
        }
    }

    private static PlannedSubtask P(string key, params string[] deps) => new()
    {
        Key = key, Description = $"do {key}", RequiredCapabilities = "x", ExpectedOutput = "text", DependsOn = [.. deps]
    };

    [Fact]
    public async Task IndependentSubtasks_RunInParallel_ThenSinkAggregates()
    {
        var h = new Harness();
        h.Plan(P("a"), P("b"), P("c", "a", "b"));

        var (result, task, log) = await h.RunAsync();

        Assert.Equal(OrchestrationTaskStatus.Completed, task.Status);
        Assert.Equal("out:c", task.FinalResult);
        Assert.Equal("out:c", result.Messages[^1].Content);

        var a = h.Executions.Single(e => e.Key == "a");
        var b = h.Executions.Single(e => e.Key == "b");
        var c = h.Executions.Single(e => e.Key == "c");
        Assert.True(a.Start < b.End && b.Start < a.End, "a and b should overlap");
        Assert.True(c.Start >= a.End && c.Start >= b.End, "c must wait for both predecessors");

        // c received only its predecessors' outputs.
        var cReq = h.Executor.ReceivedCalls().Select(x => (SubtaskExecutionRequest)x.GetArguments()[0]!).Single(r => r.Subtask.Key == "c");
        Assert.Equal(["a", "b"], cReq.Predecessors.Select(p => p.Key));
        Assert.Equal(["out:a", "out:b"], cReq.Predecessors.Select(p => p.Output));

        Assert.Contains(log, l => l.DecisionType == OrchestratorDecisionType.Decomposition);
        Assert.Contains(log, l => l.DecisionType == OrchestratorDecisionType.Aggregation);
        Assert.Equal(3, log.Count(l => l.DecisionType == OrchestratorDecisionType.Verification));
    }

    [Fact]
    public async Task MultipleSinks_AggregatedByLlm()
    {
        var h = new Harness();
        h.Plan(P("a"), P("b"));

        var (_, task, _) = await h.RunAsync();

        Assert.Equal("aggregated", task.FinalResult);
        await h.Llm.Received(1).CompleteTextAsync(Arg.Any<LlmTarget>(), Arg.Any<string>(), Arg.Is<string>(s => s.Contains("out:a") && s.Contains("out:b")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FailedSubtask_IsRetriedOnce_WithFailureContext()
    {
        var h = new Harness();
        h.Plan(P("a"));
        h.Script["a"] = new Queue<string>(["TASK_FAILED: transient", "out:a"]);

        var (_, task, log) = await h.RunAsync();

        Assert.Equal(OrchestrationTaskStatus.Completed, task.Status);
        var a = task.Subtasks.Single();
        Assert.Equal(2, a.Attempt);
        Assert.Equal(2, a.ExecutionSteps.Count);
        Assert.False(a.ExecutionSteps[0].Success);
        Assert.True(a.ExecutionSteps[1].Success);

        var second = h.Executor.ReceivedCalls().Select(x => (SubtaskExecutionRequest)x.GetArguments()[0]!).Last();
        Assert.Contains("transient", second.FailureContext);
        await h.Planner.DidNotReceive().ReplanAsync(Arg.Any<LlmTarget>(), Arg.Any<ReplanRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PersistentFailure_TriggersLocalReplan_PreservingSucceededNodes()
    {
        var h = new Harness();
        h.Plan(P("a"), P("b"), P("c", "a", "b"));
        h.Script["b"] = new Queue<string>(["TASK_FAILED: nope", "TASK_FAILED: nope"]);
        h.Replan(P("b2"), P("c2", "a", "b2"));

        var (_, task, log) = await h.RunAsync();

        Assert.Equal(OrchestrationTaskStatus.Completed, task.Status);
        Assert.Equal("out:c2", task.FinalResult);

        // 'a' was executed exactly once; b and c superseded; b2/c2 added.
        Assert.Equal(1, h.Executions.Count(e => e.Key == "a"));
        Assert.Equal(SubtaskStatus.Superseded, task.Subtasks.Single(s => s.Key == "b").Status);
        Assert.Equal(SubtaskStatus.Superseded, task.Subtasks.Single(s => s.Key == "c").Status);
        Assert.Equal(0, h.Executions.Count(e => e.Key == "c"));
        Assert.Equal(task.Subtasks.Single(s => s.Key == "b").Id, task.Subtasks.Single(s => s.Key == "b2").ParentSubtaskId);

        var replan = Assert.Single(log, l => l.DecisionType == OrchestratorDecisionType.Replanning);
        Assert.Contains("'b' failed", replan.Rationale);
        Assert.Contains("1 completed subtask(s) preserved", replan.Rationale);

        var replanRequest = (ReplanRequest)h.Planner.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(ITaskPlanner.ReplanAsync)).GetArguments()[1]!;
        Assert.Equal(["a"], replanRequest.Succeeded.Select(s => s.Key));
        Assert.Equal(["b", "c"], replanRequest.Superseded.Select(s => s.Key));
    }

    [Fact]
    public async Task ReplanBudgetExhausted_TaskFails_WithPartialResults()
    {
        var h = new Harness();
        h.Options.MaxReplansPerTask = 0;
        h.Plan(P("a"), P("b"));
        h.Script["b"] = new Queue<string>(["TASK_FAILED: nope", "TASK_FAILED: nope"]);

        var (result, task, _) = await h.RunAsync();

        Assert.Equal(OrchestrationTaskStatus.Failed, task.Status);
        Assert.Contains("re-planning budget", task.FinalResult);
        Assert.Contains("out:a", task.FinalResult);
        Assert.Equal(task.Id, result.TaskId);
    }

    [Fact]
    public async Task NoAgentAvailable_FailsSubtask()
    {
        var h = new Harness();
        h.Options.MaxReplansPerTask = 0;
        h.Plan(P("a"));
        h.Router.RouteAsync(Arg.Any<RoutingRequest>(), Arg.Any<CancellationToken>()).Returns((RoutingDecision?)null);

        var (_, task, _) = await h.RunAsync();

        Assert.Equal(OrchestrationTaskStatus.Failed, task.Status);
        Assert.Equal(SubtaskStatus.Failed, task.Subtasks.Single().Status);
        Assert.Empty(h.Executions);
    }

    [Fact]
    public async Task EveryDecision_HasRationaleAndTaskId()
    {
        var h = new Harness();
        h.Plan(P("a"), P("b", "a"));
        h.Script["a"] = new Queue<string>(["TASK_FAILED: x", "out:a"]);

        var (_, task, log) = await h.RunAsync();

        Assert.NotEmpty(log);
        Assert.All(log, l =>
        {
            Assert.Equal(task.Id, l.TaskId);
            Assert.False(string.IsNullOrWhiteSpace(l.Rationale));
        });
        Assert.All(log.Where(l => l.DecisionType == OrchestratorDecisionType.Verification), l => Assert.NotNull(l.SubtaskId));
    }
}
