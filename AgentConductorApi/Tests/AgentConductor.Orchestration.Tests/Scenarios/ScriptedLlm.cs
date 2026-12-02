using System.Collections.Concurrent;
using System.Text.Json;
using AgentConductor.Orchestration.Factory;
using AgentConductor.Orchestration.Llm;
using AgentConductor.Orchestration.Planning;

namespace AgentConductor.Orchestration.Tests.Scenarios;

public enum LlmCallKind { Plan, Replan, Spec, SpecRegen, Judge, Aggregate }

public sealed record LlmCall(LlmCallKind Kind, string Prompt);

public sealed record JudgeVerdict(bool Passed, int[] FailedCriteria, string Reason);

/// <summary>
/// Deterministic stand-in for the orchestrator's own LLM (planner, factory meta-agent, verifier judge, aggregator).
/// Replies come from queues the test fills; every call is recorded so the test can count and inspect them.
/// Everything else in the pipeline is real.
/// </summary>
public sealed class ScriptedLlm : IStructuredLlmClient
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private readonly ConcurrentQueue<LlmCall> _calls = new();
    private readonly Queue<Func<TaskPlan>> _plans = new();
    private readonly Queue<Func<TaskPlan>> _replans = new();
    private readonly Queue<AgentSpecification?> _specs = new();
    private readonly object _sync = new();

    /// <summary>Verdict for a judge prompt; null means pass. Receives the full prompt (criteria + output).</summary>
    public Func<string, JudgeVerdict?>? JudgeRule { get; set; }

    public string AggregateText { get; set; } = "AGGREGATED";

    /// <summary>Latency of a spec reply; lets parallel subtasks pile up at the factory gate deterministically.</summary>
    public TimeSpan SpecDelay { get; set; } = TimeSpan.Zero;

    public IReadOnlyList<LlmCall> Calls => [.. _calls];

    public int Count(LlmCallKind kind) => _calls.Count(c => c.Kind == kind);

    public IEnumerable<LlmCall> Of(LlmCallKind kind) => _calls.Where(c => c.Kind == kind);

    public void EnqueuePlan(Func<TaskPlan> plan) { lock (_sync) _plans.Enqueue(plan); }

    public void EnqueueReplan(Func<TaskPlan> plan) { lock (_sync) _replans.Enqueue(plan); }

    public void EnqueueSpec(AgentSpecification? spec) { lock (_sync) _specs.Enqueue(spec); }

    public async Task<T?> CompleteJsonAsync<T>(LlmTarget target, string systemPrompt, string userPrompt, CancellationToken ct) where T : class
    {
        if (typeof(T) == typeof(TaskPlan))
        {
            bool replan = userPrompt.Contains("REPLACEMENT subgraph", StringComparison.Ordinal);
            _calls.Enqueue(new LlmCall(replan ? LlmCallKind.Replan : LlmCallKind.Plan, userPrompt));
            lock (_sync)
            {
                var queue = replan ? _replans : _plans;
                return queue.Count > 0 ? (T)(object)queue.Dequeue()() : null;
            }
        }

        if (typeof(T) == typeof(AgentSpecification))
        {
            bool regen = userPrompt.Contains("failed verification", StringComparison.Ordinal);
            _calls.Enqueue(new LlmCall(regen ? LlmCallKind.SpecRegen : LlmCallKind.Spec, userPrompt));
            if (SpecDelay > TimeSpan.Zero) await Task.Delay(SpecDelay, ct);
            lock (_sync)
                return _specs.Count > 0 ? (T?)(object?)_specs.Dequeue() : null;
        }

        // Anything else is the verifier's private judgement DTO.
        _calls.Enqueue(new LlmCall(LlmCallKind.Judge, userPrompt));
        var verdict = JudgeRule?.Invoke(userPrompt) ?? new JudgeVerdict(true, [], "ok");
        string payload = JsonSerializer.Serialize(new
        {
            passed = verdict.Passed,
            failedCriteria = verdict.FailedCriteria,
            reason = verdict.Reason
        });
        return JsonSerializer.Deserialize<T>(payload, Json);
    }

    public Task<string> CompleteTextAsync(LlmTarget target, string systemPrompt, string userPrompt, CancellationToken ct)
    {
        _calls.Enqueue(new LlmCall(LlmCallKind.Aggregate, userPrompt));
        return Task.FromResult(AggregateText);
    }
}
