using System.Diagnostics;
using AgentConductor.Application.Features.Abstractions.Messaging;
using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Responses;
using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;
using AgentConductor.Domain.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AgentConductor.Application.Features.Commands;

/// <summary>
/// Executes the same task under each requested orchestrator, one after another, so wall-clock times are not
/// distorted by the runs competing for the model's rate limit. Every run gets its own session and trace, and one
/// failing strategy never aborts the comparison: its failure is a result (resilience metric of task 10).
/// </summary>
public class CompareStrategiesCommandHandler(
    IChatOrchestrator _orchestrator,
    IChatSessionStore _sessionStore,
    IAgentConfigProvider _configProvider,
    IOrchestrationTaskRepository _tasks,
    IOrchestratorLogRepository _logs,
    ILogger<CompareStrategiesCommandHandler> _logger) : ICommandHandler<CompareStrategiesCommand, ComparisonResponse>
{
    public async Task<ComparisonResponse> Handle(CompareStrategiesCommand command, CancellationToken cancellationToken)
    {
        var runs = new List<ComparisonRun>();

        foreach (string agentName in command.AgentNames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            runs.Add(await RunOneAsync(agentName, command.Message, cancellationToken));
        }

        return new ComparisonResponse(command.Message, command.Scenario, runs);
    }

    /// <summary>Strategy label shown in the comparison table.</summary>
    public static string StrategyName(AgentConfig config) => config.Type switch
    {
        AgentType.Dynamic => "Dynamic",
        AgentType.SingleAgent => "SingleAgent",
        _ => config.MultiAgentStrategy.ToString()
    };

    private async Task<ComparisonRun> RunOneAsync(string agentName, string message, CancellationToken ct)
    {
        AgentConfig config = _configProvider.GetByName(agentName);
        string strategy = StrategyName(config);

        string sessionId = _sessionStore.CreateSession();
        ChatHistory history = _sessionStore.GetOrCreate(sessionId);
        history.AddUserMessage(message);

        var trace = new OrchestrationTraceBuilder(config.Name, strategy);
        using var calls = LlmCallCounter.Begin();
        var stopwatch = Stopwatch.StartNew();

        ChatOrchestrationResult? result = null;
        string? error = null;
        try
        {
            result = await _orchestrator.OrchestrateAsync(config.Name, sessionId, history, ct, trace);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            error = ex.Message;
            _logger.LogWarning(ex, "[Compare] '{Agent}' ({Strategy}) failed.", config.Name, strategy);
        }

        stopwatch.Stop();
        OrchestrationTrace built = trace.Build();
        TokenUsageSummary usage = built.Metrics.TokenUsage;
        // Measured at the HTTP layer when available: every billed round-trip of every strategy, including tool-calling turns.
        bool measured = calls.HttpCalls > 0;
        int inputTokens = measured ? calls.HttpInputTokens : usage.TotalInputTokens + calls.OverheadInputTokens;
        int outputTokens = measured ? calls.HttpOutputTokens : usage.TotalOutputTokens + calls.OverheadOutputTokens;
        int llmCalls = measured ? calls.HttpCalls : calls.Calls;

        ChatMessageContent[] messages = result?.Messages ?? [];
        string finalAnswer = messages.LastOrDefault(m => !string.IsNullOrWhiteSpace(m.Content))?.Content ?? string.Empty;

        DynamicRunDetails? dynamicDetails = null;
        bool success = error is null && finalAnswer.Length > 0;
        if (result?.TaskId is { } taskId)
        {
            (dynamicDetails, bool completed) = await DescribeDynamicAsync(taskId, ct);
            success &= completed;
        }

        _logger.LogInformation("[Compare] '{Agent}' ({Strategy}): success={Success}, {Ms:F0} ms, {Calls} LLM call(s), {Tokens} token(s).",
            config.Name, strategy, success, stopwatch.Elapsed.TotalMilliseconds, llmCalls, inputTokens + outputTokens);

        return new ComparisonRun(
            config.Name,
            strategy,
            success,
            error,
            Math.Round(stopwatch.Elapsed.TotalMilliseconds, 1),
            llmCalls,
            inputTokens,
            outputTokens,
            inputTokens + outputTokens,
            messages.Length,
            finalAnswer,
            result?.TaskId,
            dynamicDetails);
    }

    private async Task<(DynamicRunDetails? Details, bool Completed)> DescribeDynamicAsync(Guid taskId, CancellationToken ct)
    {
        OrchestrationTask? task = await _tasks.GetByIdAsync(taskId, ct);
        if (task is null)
            return (null, true);

        IReadOnlyList<OrchestratorLog> log = await _logs.GetByTaskAsync(taskId, ct);
        int Count(OrchestratorDecisionType type) => log.Count(l => l.DecisionType == type);

        var details = new DynamicRunDetails(
            task.Status.ToString(),
            task.Subtasks.Count(s => s.Status != SubtaskStatus.Superseded),
            Count(OrchestratorDecisionType.Replanning),
            Count(OrchestratorDecisionType.AgentCreated),
            Count(OrchestratorDecisionType.AgentDeduplicated),
            Count(OrchestratorDecisionType.FallbackAgent));

        return (details, task.Status == OrchestrationTaskStatus.Completed);
    }
}
