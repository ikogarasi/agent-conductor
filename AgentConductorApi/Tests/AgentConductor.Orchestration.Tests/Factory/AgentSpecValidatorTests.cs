using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration.Factory;
using AgentConductor.Orchestration.Tools;
using NSubstitute;

namespace AgentConductor.Orchestration.Tests.Factory;

public class AgentSpecValidatorTests
{
    private static AgentSpecValidator Create()
    {
        var catalog = Substitute.For<IPluginCatalog>();
        catalog.Exists(Arg.Any<string>()).Returns(ci => ci.Arg<string>().Equals("WebSearch", StringComparison.OrdinalIgnoreCase));
        catalog.GetAll().Returns([new PluginDescriptor("WebSearch", "search")]);
        return new AgentSpecValidator(catalog);
    }

    private static AgentSpecification Valid() => new()
    {
        RoleName = "LegalAdvisorAgent",
        Capabilities = "Reviews contracts and explains regulatory obligations in fintech.",
        Instructions = "You are a legal advisor. Analyse the input and return a structured assessment.",
        Tools = ["WebSearch"]
    };

    [Fact]
    public void Validate_AcceptsWellFormedSpec()
    {
        var result = Create().Validate(Valid(), []);
        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_ReportsEachInvalidFieldOnce()
    {
        var spec = new AgentSpecification { RoleName = "bad name", Capabilities = "short", Instructions = "", Tools = ["Nope", "WebSearch"] };

        var result = Create().Validate(spec, []);

        Assert.False(result.IsValid);
        Assert.Equal(["RoleName", "Capabilities", "Instructions", "Tools"], result.InvalidFields);
    }

    [Fact]
    public void Validate_RejectsDuplicateName()
    {
        var result = Create().Validate(Valid(), [new AgentDefinition { Name = "legaladvisoragent" }]);

        Assert.Contains("RoleName", result.InvalidFields);
    }

    [Fact]
    public void Repair_FixesNameShape_DropsUnknownTools_AvoidsCollisions()
    {
        var spec = new AgentSpecification
        {
            RoleName = "legal advisor agent!",
            Capabilities = Valid().Capabilities,
            Instructions = Valid().Instructions,
            Tools = ["Nope", "websearch", "WebSearch"]
        };

        var repaired = Create().Repair(spec, [new AgentDefinition { Name = "LegalAdvisorAgent" }]);

        Assert.Equal("LegalAdvisorAgent2", repaired.RoleName);
        Assert.Equal(["WebSearch"], repaired.Tools);
        Assert.True(Create().Validate(repaired, [new AgentDefinition { Name = "LegalAdvisorAgent" }]).IsValid);
    }
}
