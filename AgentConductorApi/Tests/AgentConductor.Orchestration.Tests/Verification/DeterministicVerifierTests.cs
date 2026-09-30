using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration.Verification;

namespace AgentConductor.Orchestration.Tests.Verification;

public class DeterministicVerifierTests
{
    private static Subtask Subtask(string expected = "") => new() { Key = "s1", Description = "d", ExpectedOutput = expected };

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyOutput_Fails(string output)
    {
        var result = DeterministicVerifier.Verify(Subtask(), output);
        Assert.False(result.Passed);
        Assert.Equal(DeterministicVerifier.Method, result.Method);
    }

    [Fact]
    public void FailureMarker_FailsWithReason()
    {
        var result = DeterministicVerifier.Verify(Subtask(), "TASK_FAILED: no data source available");
        Assert.False(result.Passed);
        Assert.Contains("no data source available", result.Reason);
    }

    [Fact]
    public void JsonOutput_MissingRequiredField_Fails()
    {
        var result = DeterministicVerifier.Verify(Subtask("JSON with \"title\" and \"summary\""), "{\"title\": \"x\"}");
        Assert.False(result.Passed);
        Assert.Contains("summary", result.Reason);
    }

    [Fact]
    public void JsonOutput_WithAllFields_Passes()
    {
        var result = DeterministicVerifier.Verify(Subtask("JSON with \"title\" and \"summary\""), "```json\n{\"Title\": \"x\", \"summary\": \"y\"}\n```");
        Assert.True(result.Passed);
    }

    [Fact]
    public void PlainTextOutput_WithFieldNamesInExpectation_Passes()
    {
        var result = DeterministicVerifier.Verify(Subtask("Mention \"price\""), "The price is 5 EUR.");
        Assert.True(result.Passed);
    }
}
