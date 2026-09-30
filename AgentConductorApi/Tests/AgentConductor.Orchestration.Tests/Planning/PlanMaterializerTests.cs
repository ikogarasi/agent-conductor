using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;
using AgentConductor.Orchestration.Planning;

namespace AgentConductor.Orchestration.Tests.Planning;

public class PlanMaterializerTests
{
    [Fact]
    public void Materialize_ResolvesKeysToIds()
    {
        var plan = new TaskPlan
        {
            Subtasks =
            [
                new PlannedSubtask { Key = "s1", Description = "one" },
                new PlannedSubtask { Key = "s2", Description = "two", DependsOn = ["s1"] }
            ]
        };
        Guid taskId = Guid.NewGuid();

        var subtasks = PlanMaterializer.Materialize(plan, taskId);

        Assert.Equal(2, subtasks.Count);
        Assert.All(subtasks, s => Assert.Equal(taskId, s.TaskId));
        Assert.Equal([subtasks[0].Id], subtasks[1].DependsOn);
        Assert.Equal([0, 1], subtasks.Select(s => s.Order));
    }

    [Fact]
    public void Materialize_UsesDescriptionWhenCapabilitiesMissing()
    {
        var plan = new TaskPlan { Subtasks = [new PlannedSubtask { Key = "s1", Description = "summarise" }] };

        var subtasks = PlanMaterializer.Materialize(plan, Guid.NewGuid());

        Assert.Equal("summarise", subtasks[0].RequiredCapabilities);
    }

    [Fact]
    public void Materialize_ThrowsOnUnknownDependencyKey()
    {
        var plan = new TaskPlan { Subtasks = [new PlannedSubtask { Key = "s1", DependsOn = ["nope"] }] };

        var ex = Assert.Throws<InvalidTaskGraphException>(() => PlanMaterializer.Materialize(plan, Guid.NewGuid()));
        Assert.Contains(ex.Errors, e => e.Contains("nope"));
    }

    [Fact]
    public void Materialize_ForReplan_ResolvesExistingKeysAndRejectsReusedOnes()
    {
        var existing = new Subtask { Key = "s1", Status = SubtaskStatus.Succeeded, Order = 0 };
        var plan = new TaskPlan
        {
            Subtasks = [new PlannedSubtask { Key = "r1", DependsOn = ["s1"] }]
        };

        var created = PlanMaterializer.Materialize(plan, Guid.NewGuid(), [existing]);
        Assert.Equal([existing.Id], created[0].DependsOn);
        Assert.Equal(1, created[0].Order);

        var reused = new TaskPlan
        {
            Subtasks =
            [
                new PlannedSubtask { Key = "s1", Description = "replacement" },
                new PlannedSubtask { Key = "r2", DependsOn = ["s1"] }
            ]
        };
        var renamed = PlanMaterializer.Materialize(reused, Guid.NewGuid(), [existing]);
        Assert.Equal("s1_2", renamed[0].Key);
        Assert.Equal([renamed[0].Id], renamed[1].DependsOn);
    }
}
