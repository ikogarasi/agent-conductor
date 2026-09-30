using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration;
using AgentConductor.Orchestration.Llm;
using AgentConductor.Orchestration.Planning;
using AgentConductor.Orchestration.Tools;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace AgentConductor.Orchestration.Tests.Planning;

public class LlmTaskPlannerTests
{
    private static readonly LlmTarget Target = new("OpenAI", "gpt-test");

    private static LlmTaskPlanner Create(IStructuredLlmClient llm)
    {
        var catalog = Substitute.For<IPluginCatalog>();
        catalog.Describe().Returns("- WebSearch: search");
        return new LlmTaskPlanner(llm, catalog, Options.Create(new DynamicOrchestrationOptions()), NullLogger<LlmTaskPlanner>.Instance);
    }

    [Fact]
    public async Task PlanAsync_ReturnsModelPlan()
    {
        var llm = Substitute.For<IStructuredLlmClient>();
        var expected = new TaskPlan { Subtasks = [new PlannedSubtask { Key = "s1", Description = "d" }] };
        llm.CompleteJsonAsync<TaskPlan>(Target, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(expected);

        var plan = await Create(llm).PlanAsync(Target, "task", CancellationToken.None);

        Assert.Same(expected, plan);
        await llm.Received(1).CompleteJsonAsync<TaskPlan>(Target, Arg.Any<string>(), Arg.Is<string>(p => p.Contains("WebSearch") && p.Contains("task")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PlanAsync_FallsBackToSingleSubtaskWhenModelOutputUnusable()
    {
        var llm = Substitute.For<IStructuredLlmClient>();
        llm.CompleteJsonAsync<TaskPlan>(Target, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((TaskPlan?)null);

        var plan = await Create(llm).PlanAsync(Target, "do the thing", CancellationToken.None);

        var only = Assert.Single(plan.Subtasks);
        Assert.Equal("do the thing", only.Description);
        Assert.Empty(only.DependsOn);
    }

    [Fact]
    public async Task ReplanAsync_FallsBackToRetryNodeDependingOnSucceededPredecessors()
    {
        var llm = Substitute.For<IStructuredLlmClient>();
        llm.CompleteJsonAsync<TaskPlan>(Target, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new TaskPlan());

        var done = new Subtask { Key = "s1", Status = Domain.Enums.SubtaskStatus.Succeeded, Output = "ok" };
        var failed = new Subtask { Key = "s2", Description = "analyse", DependsOn = [done.Id] };
        var request = new ReplanRequest("task", failed, "timeout", [done], [failed]);

        var plan = await Create(llm).ReplanAsync(Target, request, CancellationToken.None);

        var only = Assert.Single(plan.Subtasks);
        Assert.Equal("s2_retry", only.Key);
        Assert.Equal(["s1"], only.DependsOn);
        Assert.Contains("timeout", only.Description);
    }
}
