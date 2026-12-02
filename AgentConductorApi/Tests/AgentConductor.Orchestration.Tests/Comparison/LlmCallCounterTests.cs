using AgentConductor.Application.Responses;

namespace AgentConductor.Orchestration.Tests.Comparison;

public class LlmCallCounterTests
{
    [Fact]
    public void Record_OutsideARun_IsANoOp()
    {
        LlmCallCounter.Record(5);

        using var counter = LlmCallCounter.Begin();
        Assert.Equal(0, counter.Calls);
    }

    [Fact]
    public async Task Record_FromParallelTasks_IsAddedToTheSameRun()
    {
        using var counter = LlmCallCounter.Begin();

        await Parallel.ForEachAsync(Enumerable.Range(0, 20), async (_, _) =>
        {
            await Task.Yield();
            LlmCallCounter.Record(1, 10, 5);
        });

        Assert.Equal(20, counter.Calls);
        Assert.Equal(200, counter.OverheadInputTokens);
        Assert.Equal(100, counter.OverheadOutputTokens);
    }

    [Fact]
    public void Dispose_RestoresTheOuterRun()
    {
        using var outer = LlmCallCounter.Begin();
        using (var inner = LlmCallCounter.Begin())
        {
            LlmCallCounter.Record();
            Assert.Equal(1, inner.Calls);
        }

        LlmCallCounter.Record();
        Assert.Equal(1, outer.Calls);
    }
}
