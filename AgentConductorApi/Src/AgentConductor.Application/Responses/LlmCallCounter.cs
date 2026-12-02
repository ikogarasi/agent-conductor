namespace AgentConductor.Application.Responses;

/// <summary>
/// Ambient per-run counter of LLM round-trips, used by the strategy comparison (FR-09).
/// A run is bracketed with <see cref="Begin"/>; every component that talks to the model calls
/// <see cref="Record"/>. The counter lives in an <see cref="AsyncLocal{T}"/> holding a reference, so calls made from
/// parallel subtasks (which inherit the execution context) are added to the same instance. Outside a bracketed run
/// <see cref="Record"/> is a no-op, so normal requests pay nothing.
/// </summary>
public sealed class LlmCallCounter : IDisposable
{
    private static readonly AsyncLocal<LlmCallCounter?> Current = new();

    private readonly LlmCallCounter? _previous;
    private int _calls;
    private int _overheadInputTokens;
    private int _overheadOutputTokens;
    private int _httpCalls;
    private int _httpInputTokens;
    private int _httpOutputTokens;

    private LlmCallCounter(LlmCallCounter? previous) => _previous = previous;

    /// <summary>LLM round-trips recorded so far (agent turns, planner, factory, judge, group-chat selector).</summary>
    public int Calls => Volatile.Read(ref _calls);

    /// <summary>
    /// Tokens spent by orchestrator-internal calls (planner, factory, aggregation, judge). Agent-turn tokens are
    /// already reported by the trace and are deliberately not duplicated here.
    /// </summary>
    public int OverheadInputTokens => Volatile.Read(ref _overheadInputTokens);

    public int OverheadOutputTokens => Volatile.Read(ref _overheadOutputTokens);

    /// <summary>
    /// Ground truth measured at the HTTP layer: every chat-completion response of the run, whoever made the call
    /// (agent turns including each tool-calling round-trip, planner, factory, judge, group-chat selector).
    /// Zero when the vendor connector is not routed through the usage handler.
    /// </summary>
    public int HttpCalls => Volatile.Read(ref _httpCalls);

    public int HttpInputTokens => Volatile.Read(ref _httpInputTokens);

    public int HttpOutputTokens => Volatile.Read(ref _httpOutputTokens);

    public static LlmCallCounter Begin()
    {
        var counter = new LlmCallCounter(Current.Value);
        Current.Value = counter;
        return counter;
    }

    public static void Record(int calls = 1, int overheadInputTokens = 0, int overheadOutputTokens = 0)
    {
        LlmCallCounter? counter = Current.Value;
        if (counter is null) return;

        Interlocked.Add(ref counter._calls, calls);
        Interlocked.Add(ref counter._overheadInputTokens, overheadInputTokens);
        Interlocked.Add(ref counter._overheadOutputTokens, overheadOutputTokens);
    }

    /// <summary>Records one completed chat-completion round-trip on this counter and every enclosing counter.</summary>
    public static void RecordHttp(int inputTokens, int outputTokens)
    {
        for (LlmCallCounter? counter = Current.Value; counter is not null; counter = counter._previous)
        {
            Interlocked.Increment(ref counter._httpCalls);
            Interlocked.Add(ref counter._httpInputTokens, inputTokens);
            Interlocked.Add(ref counter._httpOutputTokens, outputTokens);
        }
    }

    public void Dispose() => Current.Value = _previous;
}
