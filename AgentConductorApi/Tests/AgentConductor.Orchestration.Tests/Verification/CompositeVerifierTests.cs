using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration;
using AgentConductor.Orchestration.Llm;
using AgentConductor.Orchestration.Verification;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace AgentConductor.Orchestration.Tests.Verification;

public class CompositeVerifierTests
{
    private static readonly LlmTarget Target = new("OpenAI", "gpt-test");

    private static Subtask WithCriteria(params string[] criteria) =>
        new() { Key = "s1", Description = "d", VerificationCriteria = [.. criteria] };

    private static CompositeVerifier Create(IStructuredLlmClient llm, bool criteria = true, bool judge = false)
    {
        var options = new DynamicOrchestrationOptions
        {
            Verification = { UseGeneratedCriteria = criteria, UseLlmJudge = judge }
        };
        return new CompositeVerifier(llm, Options.Create(options));
    }

    [Fact]
    public async Task DeterministicFailure_SkipsTheJudge()
    {
        var llm = Substitute.For<IStructuredLlmClient>();

        var result = await Create(llm).VerifyAsync(WithCriteria("lists three items"), "", Target, CancellationToken.None);

        Assert.False(result.Passed);
        Assert.Equal(DeterministicVerifier.Method, result.Method);
        Assert.Empty(llm.ReceivedCalls());
    }

    [Fact]
    public async Task NoCriteriaAndJudgeDisabled_UsesDeterministicResultOnly()
    {
        var llm = Substitute.For<IStructuredLlmClient>();

        var result = await Create(llm).VerifyAsync(WithCriteria(), "some output", Target, CancellationToken.None);

        Assert.True(result.Passed);
        Assert.Equal(DeterministicVerifier.Method, result.Method);
    }

    [Fact]
    public async Task CriteriaDisabled_DoesNotCallTheJudge()
    {
        var llm = Substitute.For<IStructuredLlmClient>();

        var result = await Create(llm, criteria: false).VerifyAsync(WithCriteria("lists three items"), "some output", Target, CancellationToken.None);

        Assert.True(result.Passed);
        Assert.Equal(DeterministicVerifier.Method, result.Method);
        Assert.Empty(llm.ReceivedCalls());
    }

    [Fact]
    public async Task UnusableJudgeResponse_FallsBackToDeterministicPass()
    {
        var llm = Substitute.For<IStructuredLlmClient>();

        var result = await Create(llm).VerifyAsync(WithCriteria("lists three items"), "some output", Target, CancellationToken.None);

        Assert.True(result.Passed);
        Assert.Equal(CompositeVerifier.CriteriaMethod, result.Method);
    }
}
