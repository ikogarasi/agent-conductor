using System.Diagnostics;

namespace AgentConductor.Application.Responses;

/// <summary>
/// Collects trace steps and per-agent metrics during one orchestration. Thread-safe: the Dynamic strategy
/// records steps from parallel subtasks. Sequential callers may use <see cref="BeginStep"/> / <see cref="AddStep(string,string,string,int,int)"/>;
/// parallel callers measure their own elapsed time and use the explicit-elapsed overload.
/// </summary>
public class OrchestrationTraceBuilder
{
    private readonly string _orchestratorName;
    private readonly string _strategy;
    private readonly Stopwatch _totalStopwatch = Stopwatch.StartNew();
    private readonly Stopwatch _stepStopwatch = new();
    private readonly List<TraceStep> _steps = [];
    private readonly Dictionary<string, double> _perAgentMs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (int Input, int Output)> _perAgentTokens = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _sync = new();
    private int _totalInputTokens;
    private int _totalOutputTokens;
    private int _order;

    public OrchestrationTraceBuilder(string orchestratorName, string strategy)
    {
        _orchestratorName = orchestratorName;
        _strategy = strategy;
    }

    public void BeginStep() => _stepStopwatch.Restart();

    public void AddStep(string eventType, string agentName, string detail,
        int inputTokens = 0, int outputTokens = 0)
    {
        double elapsed = _stepStopwatch.Elapsed.TotalMilliseconds;
        _stepStopwatch.Restart();
        AddStep(eventType, agentName, detail, elapsed, inputTokens, outputTokens);
    }

    public void AddStep(string eventType, string agentName, string detail, double elapsedMs,
        int inputTokens, int outputTokens)
    {
        lock (_sync)
        {
            _steps.Add(new TraceStep(
                ++_order,
                eventType,
                agentName,
                detail,
                Math.Round(elapsedMs, 2),
                DateTime.UtcNow,
                inputTokens,
                outputTokens));

            if (!string.IsNullOrEmpty(agentName))
            {
                _perAgentMs.TryAdd(agentName, 0);
                _perAgentMs[agentName] += elapsedMs;
            }

            if (inputTokens > 0 || outputTokens > 0)
            {
                _totalInputTokens += inputTokens;
                _totalOutputTokens += outputTokens;

                if (!string.IsNullOrEmpty(agentName))
                {
                    _perAgentTokens.TryAdd(agentName, (0, 0));
                    var current = _perAgentTokens[agentName];
                    _perAgentTokens[agentName] = (current.Input + inputTokens, current.Output + outputTokens);
                }
            }
        }
    }

    /// <summary>
    /// Adds the tokens of the orchestrator's own LLM calls (planner, replanner, agent factory, judge, aggregation) as one step,
    /// so single-run totals match what the strategy comparison reports.
    /// </summary>
    public void AddOrchestratorOverhead(int llmCalls, int inputTokens, int outputTokens)
    {
        if (inputTokens == 0 && outputTokens == 0) return;
        AddStep("orchestrator_overhead", _orchestratorName,
            $"Planner / replanner / agent factory / judge LLM calls (not attributed to a subtask). Total LLM round-trips in this run, including agent turns: {llmCalls}.",
            0, inputTokens, outputTokens);
    }

    /// <summary>
    /// Same step as <see cref="AddOrchestratorOverhead"/>, but derived from the run's measured totals: whatever the
    /// run consumed beyond the tokens attributed to agents is the orchestrator's own overhead.
    /// </summary>
    public void AddOrchestratorOverheadFromTotals(int llmCalls, int runInputTokens, int runOutputTokens)
    {
        int overheadInput, overheadOutput;
        lock (_sync)
        {
            overheadInput = Math.Max(0, runInputTokens - _totalInputTokens);
            overheadOutput = Math.Max(0, runOutputTokens - _totalOutputTokens);
        }

        AddOrchestratorOverhead(llmCalls, overheadInput, overheadOutput);
    }

    public OrchestrationTrace Build()
    {
        _totalStopwatch.Stop();

        lock (_sync)
        {
            var roundedPerAgent = _perAgentMs.ToDictionary(
                kv => kv.Key,
                kv => Math.Round(kv.Value, 2));

            var perAgentUsage = _perAgentTokens.ToDictionary(
                kv => kv.Key,
                kv => new AgentTokenUsage(kv.Value.Input, kv.Value.Output, kv.Value.Input + kv.Value.Output));

            var tokenUsage = new TokenUsageSummary(
                _totalInputTokens,
                _totalOutputTokens,
                _totalInputTokens + _totalOutputTokens,
                perAgentUsage);

            var metrics = new TraceMetrics(
                Math.Round(_totalStopwatch.Elapsed.TotalMilliseconds, 2),
                _steps.Count,
                _perAgentMs.Count,
                roundedPerAgent,
                tokenUsage);

            return new OrchestrationTrace(_orchestratorName, _strategy, [.. _steps], metrics);
        }
    }
}
