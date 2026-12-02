using AgentConductor.Orchestration.Execution;
using AgentConductor.Orchestration.Planning;

namespace AgentConductor.Orchestration.Tests.Planning;

public class PlanMaterializerVerificationTests
{
    [Fact]
    public void Materialize_CopiesOutputFieldsAndCriteria_DroppingBlanksAndDuplicates()
    {
        var plan = new TaskPlan
        {
            Subtasks =
            [
                new PlannedSubtask
                {
                    Key = "s1",
                    Description = "collect",
                    OutputFields = ["products", " ", "Products", "priceRange"],
                    Verification = ["lists three products", "", "lists three products"]
                }
            ]
        };

        var subtask = Assert.Single(PlanMaterializer.Materialize(plan, Guid.NewGuid()));

        Assert.Equal(["products", "priceRange"], subtask.OutputFields);
        Assert.Equal(["lists three products"], subtask.VerificationCriteria);
    }

    [Fact]
    public void ExecutorInput_StatesOutputFormatCriteriaAndPredecessorFields()
    {
        var upstream = new AgentConductor.Domain.Entities.Subtask
        {
            Key = "s1", Description = "collect", Output = "{\"products\": [\"a\"]}", OutputFields = ["products"]
        };
        var subtask = new AgentConductor.Domain.Entities.Subtask
        {
            Key = "s2", Description = "compare s1.products", OutputFields = ["table"], VerificationCriteria = ["has a price column"]
        };

        string input = SubtaskExecutor.BuildInput(subtask, [upstream], failureContext: null);

        Assert.Contains("\"table\"", input);
        Assert.Contains("has a price column", input);
        Assert.Contains("s1.products", input);
    }
}
