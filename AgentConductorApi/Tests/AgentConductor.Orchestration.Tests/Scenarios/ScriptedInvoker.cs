using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using AgentConductor.Orchestration.Execution;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AgentConductor.Orchestration.Tests.Scenarios;

public sealed record Invocation(string AgentName, string Key, string Input, DateTime Start, DateTime End);

/// <summary>
/// Replaces the real agent invoker: no model is called. By default a subtask answers "out:&lt;key&gt;";
/// <see cref="Behave"/> overrides that per subtask key and may throw to simulate a failing tool or backend.
/// Subtasks are identified by the "Work item &lt;key&gt;" description the scenario plans use.
/// </summary>
public sealed partial class ScriptedInvoker : IAgentInvoker
{
    private readonly ConcurrentQueue<Invocation> _invocations = new();
    private readonly ConcurrentDictionary<string, int> _attempts = new();
    private readonly ConcurrentDictionary<string, Func<int, string>> _behaviours = new();

    /// <summary>Simulated latency of one agent call.</summary>
    public TimeSpan Delay { get; set; } = TimeSpan.Zero;

    public IReadOnlyList<Invocation> Invocations => [.. _invocations];

    public IReadOnlyList<Invocation> For(string key) => [.. _invocations.Where(i => i.Key == key)];

    /// <summary>Overrides the reply of a subtask; the argument is the 1-based attempt number for that key.</summary>
    public void Behave(string key, Func<int, string> reply) => _behaviours[key] = reply;

    public async Task<AgentInvocationResult> InvokeAsync(ChatCompletionAgent agent, ChatHistory history, CancellationToken ct)
    {
        string input = history.LastOrDefault(m => m.Role == AuthorRole.User)?.Content ?? string.Empty;
        string key = KeyOf(input);
        var start = DateTime.UtcNow;
        if (Delay > TimeSpan.Zero) await Task.Delay(Delay, ct);

        int attempt = _attempts.AddOrUpdate(key, 1, (_, n) => n + 1);
        try
        {
            string reply = _behaviours.TryGetValue(key, out var f) ? f(attempt) : $"out:{key}";
            return new AgentInvocationResult([new ChatMessageContent(AuthorRole.Assistant, reply)], 10, 5);
        }
        finally
        {
            _invocations.Enqueue(new Invocation(agent.Name ?? string.Empty, key, input, start, DateTime.UtcNow));
        }
    }

    /// <summary>The key of the subtask being executed: the first "Work item X" after the SUBTASK header.</summary>
    public static string KeyOf(string input)
    {
        var m = OwnItem().Match(input);
        return m.Success ? m.Groups[1].Value : "?";
    }

    [GeneratedRegex(@"SUBTASK:\r?\n[^\r\n]*Work item (\w+)")]
    private static partial Regex OwnItem();
}
