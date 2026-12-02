using AgentConductor.Domain.Enums;
using AgentConductor.Orchestration.Verification;
using static AgentConductor.Orchestration.Tests.Scenarios.ScenarioHarness;
using static AgentConductor.Orchestration.Tests.Scenarios.KeywordEmbeddingService;

namespace AgentConductor.Orchestration.Tests.Scenarios;

/// <summary>
/// Part A of the evaluation: does the Dynamic strategy do what the architecture promises?
/// Each test runs the real pipeline against scripted model replies, so the outcome is deterministic and free.
/// </summary>
public class DynamicScenarioTests
{
    // ======================================================================================================
    // A1  Decomposition and parallelism
    // ======================================================================================================

    [Fact]
    public async Task A1_IndependentBranches_RunConcurrently_AndJoinOnlyWhenAllPredecessorsAreDone()
    {
        var h = new ScenarioHarness("ResearcherAgent", "AnalystAgent", "WriterAgent");
        h.Invoker.Delay = TimeSpan.FromMilliseconds(80);
        h.Llm.EnqueuePlan(Plan(
            Node("s1", Research, criteria: ["lists findings"]),
            Node("s2", Calc, criteria: ["gives a number"]),
            Node("s3", Research, criteria: ["lists findings"]),
            Node("s4", Writing, dependsOn: ["s1", "s2", "s3"], criteria: ["is a report"])));

        var run = await h.RunAsync();

        Assert.Equal(OrchestrationTaskStatus.Completed, run.Task.Status);
        Assert.Equal("out:s4", run.Task.FinalResult);
        Assert.Equal(4, run.Task.Subtasks.Count);
        Assert.Equal(3, run.Node("s4").DependsOn.Count);

        // The three leaves overlap in time; the join starts after the last of them ended.
        var leaves = new[] { "s1", "s2", "s3" }.Select(k => Assert.Single(h.Invoker.For(k))).ToList();
        Assert.True(leaves.Max(l => l.Start) < leaves.Min(l => l.End), "leaf subtasks must run concurrently");
        var join = Assert.Single(h.Invoker.For("s4"));
        Assert.True(join.Start >= leaves.Max(l => l.End), "join must wait for all predecessors");

        // Variable binding: the join sees exactly its predecessors' outputs, a leaf sees no sibling output.
        Assert.All(new[] { "out:s1", "out:s2", "out:s3" }, o => Assert.Contains(o, join.Input));
        Assert.DoesNotContain("out:s2", leaves[0].Input);

        // Capability matching picked the specialist each time, and nothing was synthesized.
        Assert.Equal("ResearcherAgent", run.Node("s1").AssignedAgentName);
        Assert.Equal("AnalystAgent", run.Node("s2").AssignedAgentName);
        Assert.Equal("ResearcherAgent", run.Node("s3").AssignedAgentName);
        Assert.Equal("WriterAgent", run.Node("s4").AssignedAgentName);
        Assert.Equal(0, run.Count(OrchestratorDecisionType.AgentCreated));

        // Cost accounting: one planning call, one criteria judge call per node, nothing else.
        Assert.Equal(1, h.Llm.Count(LlmCallKind.Plan));
        Assert.Equal(4, h.Llm.Count(LlmCallKind.Judge));
        Assert.Equal(0, h.Llm.Count(LlmCallKind.Replan) + h.Llm.Count(LlmCallKind.Spec) + h.Llm.Count(LlmCallKind.Aggregate));

        // Every decision is observable.
        Assert.Equal(1, run.Count(OrchestratorDecisionType.Decomposition));
        Assert.Equal(4, run.Count(OrchestratorDecisionType.CapabilityMatch));
        Assert.Equal(4, run.Count(OrchestratorDecisionType.Routing));
        Assert.Equal(4, run.Count(OrchestratorDecisionType.Verification));
        Assert.Equal(1, run.Count(OrchestratorDecisionType.Aggregation));
    }

    [Fact]
    public async Task A1_MaxParallelism_IsRespected()
    {
        var h = new ScenarioHarness("ResearcherAgent", "WriterAgent");
        h.Options.MaxParallelism = 2;
        h.Invoker.Delay = TimeSpan.FromMilliseconds(60);
        h.Llm.EnqueuePlan(Plan(
            Node("s1", Research), Node("s2", Research), Node("s3", Research), Node("s4", Research),
            Node("s5", Writing, dependsOn: ["s1", "s2", "s3", "s4"])));

        var run = await h.RunAsync();

        Assert.Equal(OrchestrationTaskStatus.Completed, run.Task.Status);
        var inv = h.Invoker.Invocations.Where(i => i.Key != "s5").ToList();
        int peak = inv.Max(a => inv.Count(b => b.Start <= a.Start && a.Start < b.End));
        Assert.True(peak <= 2, $"observed {peak} concurrent agent calls with MaxParallelism=2");
        Assert.True(peak >= 2, "two-wide parallelism should actually be used");
    }

    // ======================================================================================================
    // A2  Missing competence: the pool is thin, the system must build what it lacks, once
    // ======================================================================================================

    [Fact]
    public async Task A2_MissingCompetence_SynthesizesSpecialist_AndPersistsItForTheSession()
    {
        var h = new ScenarioHarness("ResearcherAgent", "WriterAgent");
        h.Llm.EnqueuePlan(Plan(
            Node("s1", Research),
            Node("s2", Legal),
            Node("s3", Writing, dependsOn: ["s1", "s2"])));
        h.Llm.EnqueueSpec(Spec("LegalAdvisorAgent", Legal, "WebSearch"));

        var run = await h.RunAsync(sessionId: "sess-A2");

        Assert.Equal(OrchestrationTaskStatus.Completed, run.Task.Status);
        Assert.Equal("LegalAdvisorAgent", run.Node("s2").AssignedAgentName);
        Assert.NotNull(run.Node("s2").AssignedAgentId);
        Assert.Equal("ResearcherAgent", run.Node("s1").AssignedAgentName);
        Assert.Equal("WriterAgent", run.Node("s3").AssignedAgentName);

        Assert.Equal(1, run.Count(OrchestratorDecisionType.AgentCreated));
        Assert.Equal(0, run.Count(OrchestratorDecisionType.FallbackAgent));
        Assert.Equal(1, run.Registry.DynamicAgentsCreatedThisRun);
        Assert.Equal(1, h.Llm.Count(LlmCallKind.Spec));

        var stored = Assert.Single(h.Store.Agents.Values);
        Assert.True(stored.IsDynamicallyCreated);
        Assert.Equal("sess-A2", stored.SessionId);
        Assert.Equal(run.Node("s2").Id, stored.SourceSubtaskId);
        Assert.Equal(["WebSearch"], stored.ToolSet);
    }

    [Fact]
    public async Task A2_SynthesizedAgent_IsReusedByALaterTaskInTheSameSession_WithoutAnotherFactoryCall()
    {
        var h = new ScenarioHarness("ResearcherAgent", "WriterAgent");
        h.Llm.EnqueuePlan(Plan(Node("s1", Legal)));
        h.Llm.EnqueueSpec(Spec("LegalAdvisorAgent", Legal, "WebSearch"));
        await h.RunAsync(sessionId: "sess");
        Assert.Equal(1, h.Llm.Count(LlmCallKind.Spec));

        h.Llm.EnqueuePlan(Plan(Node("s1", Legal)));
        var second = await h.RunAsync(sessionId: "sess");

        Assert.Equal("LegalAdvisorAgent", second.Node("s1").AssignedAgentName);
        Assert.Equal(0, second.Count(OrchestratorDecisionType.AgentCreated));
        Assert.Equal(0, second.Registry.DynamicAgentsCreatedThisRun);
        Assert.Equal(1, h.Llm.Count(LlmCallKind.Spec));   // still just the first one
        Assert.Single(h.Store.Agents);
    }

    [Fact]
    public async Task A2_TwoSubtasksNeedingTheSameNewCompetence_ProduceOneAgent_NotTwins()
    {
        var h = new ScenarioHarness("ResearcherAgent", "WriterAgent");
        h.Llm.SpecDelay = TimeSpan.FromMilliseconds(60);   // both nodes reach the factory gate before the first agent exists
        h.Llm.EnqueuePlan(Plan(
            Node("s1", Legal),
            Node("s2", Legal),
            Node("s3", Writing, dependsOn: ["s1", "s2"])));
        h.Llm.EnqueueSpec(Spec("LegalAdvisorAgent", Legal, "WebSearch"));
        h.Llm.EnqueueSpec(Spec("ContractReviewerAgent", "Contract analysis and regulatory compliance review.", "WebSearch"));

        var run = await h.RunAsync();

        Assert.Equal(OrchestrationTaskStatus.Completed, run.Task.Status);
        Assert.Equal(1, run.Count(OrchestratorDecisionType.AgentCreated));
        Assert.Equal(1, run.Count(OrchestratorDecisionType.AgentDeduplicated));
        Assert.Equal(1, run.Registry.DynamicAgentsCreatedThisRun);

        var agent = Assert.Single(h.Store.Agents.Values);
        Assert.Contains("Also:", agent.Capabilities);             // absorbed the second requirement
        Assert.Equal(run.Node("s1").AssignedAgentName, run.Node("s2").AssignedAgentName);
    }

    [Fact]
    public async Task A2_BudgetExhausted_RoutesRemainingSubtasksToFallbackAgent()
    {
        var h = new ScenarioHarness("ResearcherAgent", "WriterAgent");
        h.Options.MaxDynamicAgentsPerTask = 1;
        h.Llm.SpecDelay = TimeSpan.FromMilliseconds(60);
        h.Llm.EnqueuePlan(Plan(
            Node("s1", Legal),
            Node("s2", Finance),
            Node("s3", Writing, dependsOn: ["s1", "s2"])));
        h.Llm.EnqueueSpec(Spec("LegalAdvisorAgent", Legal, "WebSearch"));
        h.Llm.EnqueueSpec(Spec("FinanceAnalystAgent", Finance, "Calculator"));

        var run = await h.RunAsync();

        Assert.Equal(OrchestrationTaskStatus.Completed, run.Task.Status);
        Assert.Equal(1, run.Count(OrchestratorDecisionType.AgentCreated));
        Assert.Equal(1, run.Count(OrchestratorDecisionType.FallbackAgent));
        Assert.Equal(1, h.Llm.Count(LlmCallKind.Spec));           // the budget check precedes the meta-agent call
        Assert.Single(h.Store.Agents);

        var assigned = new[] { run.Node("s1").AssignedAgentName, run.Node("s2").AssignedAgentName };
        Assert.Contains(Fallback, assigned);
        Assert.Equal(1, assigned.Count(n => n != Fallback));
    }

    [Fact]
    public async Task A2_InvalidSpec_IsRegeneratedWithTargetedFeedback_BeforeAnyAgentExists()
    {
        var h = new ScenarioHarness("ResearcherAgent", "WriterAgent");
        h.Llm.EnqueuePlan(Plan(Node("s1", Legal)));
        h.Llm.EnqueueSpec(Spec("LegalAdvisorAgent", Legal, "Teleport"));        // tool not in catalog
        h.Llm.EnqueueSpec(Spec("LegalAdvisorAgent", Legal, "WebSearch"));

        var run = await h.RunAsync();

        Assert.Equal(1, run.Count(OrchestratorDecisionType.AgentCreated));
        Assert.Equal(1, h.Llm.Count(LlmCallKind.Spec));
        Assert.Equal(1, h.Llm.Count(LlmCallKind.SpecRegen));
        Assert.Contains("Tools", h.Llm.Of(LlmCallKind.SpecRegen).Single().Prompt);
        var stored = Assert.Single(h.Store.Agents.Values);
        Assert.Equal(["WebSearch"], stored.ToolSet);
    }

    [Fact]
    public async Task A2_UnusableSpec_FallsBackInsteadOfFailing()
    {
        var h = new ScenarioHarness("ResearcherAgent", "WriterAgent");
        h.Llm.EnqueuePlan(Plan(Node("s1", Legal)));
        h.Llm.EnqueueSpec(null);

        var run = await h.RunAsync();

        Assert.Equal(OrchestrationTaskStatus.Completed, run.Task.Status);
        Assert.Equal(Fallback, run.Node("s1").AssignedAgentName);
        Assert.Equal(1, run.Count(OrchestratorDecisionType.FallbackAgent));
        Assert.Empty(h.Store.Agents);
    }

    // ======================================================================================================
    // A3  Fault recovery: retry what is transient, re-plan what is not, never redo finished work
    // ======================================================================================================

    [Fact]
    public async Task A3_TransientFailure_IsRetriedOnce_WithoutReplanning()
    {
        var h = new ScenarioHarness("ResearcherAgent", "WriterAgent");
        h.Llm.EnqueuePlan(Plan(Node("s1", Research), Node("s2", Writing, dependsOn: ["s1"])));
        h.Invoker.Behave("s1", n => n == 1 ? throw new TimeoutException("upstream timeout") : "out:s1");

        var run = await h.RunAsync();

        Assert.Equal(OrchestrationTaskStatus.Completed, run.Task.Status);
        Assert.Equal(2, run.Node("s1").Attempt);
        Assert.Equal(0, h.Llm.Count(LlmCallKind.Replan));
        Assert.Equal(0, run.Count(OrchestratorDecisionType.Replanning));
        Assert.Contains("upstream timeout", h.Invoker.For("s1")[1].Input);   // the retry carries the failure context
    }

    [Fact]
    public async Task A3_EmptyResult_IsRejectedByDeterministicCheck_AndRetried()
    {
        var h = new ScenarioHarness("ResearcherAgent");
        h.Llm.EnqueuePlan(Plan(Node("s1", Research)));
        h.Invoker.Behave("s1", n => n == 1 ? "" : "out:s1");

        var run = await h.RunAsync();

        Assert.Equal(OrchestrationTaskStatus.Completed, run.Task.Status);
        Assert.Equal(2, run.Node("s1").Attempt);
        Assert.False(run.Node("s1").ExecutionSteps[0].Success);
        Assert.Contains("no output", run.Node("s1").ExecutionSteps[0].ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, h.Llm.Count(LlmCallKind.Judge));          // deterministic check failed first: no judge call spent
    }

    [Fact]
    public async Task A3_CorruptedValue_IsCaughtByPlannerCriteria_AndNeverReachesDownstream()
    {
        var h = new ScenarioHarness("ResearcherAgent", "WriterAgent");
        h.Llm.EnqueuePlan(Plan(
            Node("s1", Research, criteria: ["price is a finite number"]),
            Node("s2", Writing, dependsOn: ["s1"])));
        h.Llm.JudgeRule = prompt => prompt.Contains("NaN")
            ? new JudgeVerdict(false, [1], "price is not a number")
            : null;
        h.Invoker.Behave("s1", n => n == 1 ? "price: NaN" : "price: 42");

        var run = await h.RunAsync();

        Assert.Equal(OrchestrationTaskStatus.Completed, run.Task.Status);
        Assert.Equal(2, run.Node("s1").Attempt);
        Assert.Equal("price: 42", run.Node("s1").Output);

        var s2Input = Assert.Single(h.Invoker.For("s2")).Input;
        Assert.Contains("price: 42", s2Input);
        Assert.DoesNotContain("NaN", s2Input);

        var verdicts = run.Log.Where(l => l.DecisionType == OrchestratorDecisionType.Verification && l.Rationale.StartsWith("[s1]")).ToList();
        Assert.Equal(2, verdicts.Count);
        var failedVerdict = Assert.Single(verdicts, v => v.Rationale.Contains(" failed "));
        Assert.Contains(CompositeVerifier.CriteriaMethod, failedVerdict.Rationale);
        Assert.Single(verdicts, v => v.Rationale.Contains(" passed "));
        Assert.Equal(0, run.Count(OrchestratorDecisionType.Replanning));
    }

    [Fact]
    public async Task A3_MissingDeclaredField_FailsDeterministically_BeforeTheJudgeIsAsked()
    {
        var h = new ScenarioHarness("ResearcherAgent");
        h.Llm.EnqueuePlan(Plan(Node("s1", Research, criteria: ["price present"], fields: ["price"])));
        h.Invoker.Behave("s1", n => n == 1 ? "{\"price\": \"\"}" : "{\"price\": 42}");

        var run = await h.RunAsync();

        Assert.Equal(OrchestrationTaskStatus.Completed, run.Task.Status);
        Assert.Equal(2, run.Node("s1").Attempt);
        Assert.Equal(1, h.Llm.Count(LlmCallKind.Judge));          // only the second attempt reached the judge
    }

    [Fact]
    public async Task A3_PermanentFailure_ReplansOnlyTheFailedSubgraph_AndKeepsFinishedWork()
    {
        var h = new ScenarioHarness("ResearcherAgent", "AnalystAgent", "WriterAgent");
        // s1 research | s2 math (will fail for good) -> s3 write | s4 research (independent of s2) depends on s1
        h.Llm.EnqueuePlan(Plan(
            Node("s1", Research),
            Node("s2", Calc),
            Node("s3", Writing, dependsOn: ["s2"]),
            Node("s4", Research, dependsOn: ["s1"])));
        h.Llm.EnqueueReplan(Plan(
            Node("r1", Calc, dependsOn: ["s1"]),
            Node("r2", Writing, dependsOn: ["r1"])));
        h.Invoker.Behave("s2", _ => throw new InvalidOperationException("calculator backend down"));
        h.Llm.AggregateText = "AGG";

        var run = await h.RunAsync();

        Assert.Equal(OrchestrationTaskStatus.Completed, run.Task.Status);
        Assert.Equal("AGG", run.Task.FinalResult);

        // Finished and independent work was not redone.
        Assert.Single(h.Invoker.For("s1"));
        Assert.Single(h.Invoker.For("s4"));
        // The failed node was tried twice (original + one retry), its descendant never ran.
        Assert.Equal(2, h.Invoker.For("s2").Count);
        Assert.Empty(h.Invoker.For("s3"));

        // Cascade radius: exactly the failed node and its descendant were superseded.
        Assert.Equal(SubtaskStatus.Superseded, run.Node("s2").Status);
        Assert.Equal(SubtaskStatus.Superseded, run.Node("s3").Status);
        Assert.Equal(SubtaskStatus.Succeeded, run.Node("s1").Status);
        Assert.Equal(SubtaskStatus.Succeeded, run.Node("s4").Status);
        Assert.Equal(SubtaskStatus.Succeeded, run.Node("r1").Status);
        Assert.Equal(SubtaskStatus.Succeeded, run.Node("r2").Status);

        var replan = Assert.Single(run.Log, l => l.DecisionType == OrchestratorDecisionType.Replanning);
        Assert.Contains("'s2' failed", replan.Rationale);
        Assert.Contains("completed subtask(s) preserved", replan.Rationale);

        var prompt = Assert.Single(h.Llm.Of(LlmCallKind.Replan)).Prompt;
        Assert.Contains("calculator backend down", prompt);       // the planner was told why it failed
        Assert.Equal(1, h.Llm.Count(LlmCallKind.Aggregate));      // two sinks (s4, r2) -> one aggregation call
    }

    [Fact]
    public async Task A3_ReplanBudgetExhausted_EndsAsFailed_ButKeepsPartialResults()
    {
        var h = new ScenarioHarness("ResearcherAgent", "AnalystAgent");
        h.Options.MaxReplansPerTask = 1;
        h.Llm.EnqueuePlan(Plan(Node("s1", Research), Node("s2", Calc, dependsOn: ["s1"])));
        h.Llm.EnqueueReplan(Plan(Node("r1", Calc, dependsOn: ["s1"])));
        h.Invoker.Behave("s2", _ => throw new InvalidOperationException("down"));
        h.Invoker.Behave("r1", _ => throw new InvalidOperationException("still down"));

        var run = await h.RunAsync();

        Assert.Equal(OrchestrationTaskStatus.Failed, run.Task.Status);
        Assert.Contains("re-planning budget", run.Task.FinalResult);
        Assert.Contains("out:s1", run.Task.FinalResult);          // the finished branch is reported, not discarded
        Assert.Equal(1, h.Llm.Count(LlmCallKind.Replan));
    }
}
