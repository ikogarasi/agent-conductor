using System.Diagnostics;

namespace AgentConductor.Application.Responses;

public class OrchestrationTraceBuilder
{
    private readonly string _orchestratorName;
    private readonly string _strategy;
    private readonly Stopwatch _totalStopwatch = Stopwatch.StartNew();
    private readonly Stopwatch _stepStopwatch = new();
    private readonly List<TraceStep> _steps = [];
    private readonly Dictionary<string, double> _perAgentMs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (int Input, int Output)> _perAgentTokens = new(StringComparer.OrdinalIgnoreCase);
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

        _steps.Add(new TraceStep(
            ++_order,
            eventType,
            agentName,
            detail,
            Math.Round(elapsed, 2),
            DateTime.UtcNow,
            inputTokens,
            outputTokens));

        if (!string.IsNullOrEmpty(agentName))
        {
            if (!_perAgentMs.ContainsKey(agentName))
                _perAgentMs[agentName] = 0;
            _perAgentMs[agentName] += elapsed;
        }

        if (inputTokens > 0 || outputTokens > 0)
        {
            _totalInputTokens += inputTokens;
            _totalOutputTokens += outputTokens;

            if (!string.IsNullOrEmpty(agentName))
            {
                if (!_perAgentTokens.ContainsKey(agentName))
                    _perAgentTokens[agentName] = (0, 0);

                var current = _perAgentTokens[agentName];
                _perAgentTokens[agentName] = (current.Input + inputTokens, current.Output + outputTokens);
            }
        }
    }

    public OrchestrationTrace Build()
    {
        _totalStopwatch.Stop();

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

        return new OrchestrationTrace(_orchestratorName, _strategy, _steps, metrics);
    }
}
