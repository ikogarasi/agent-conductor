using System.Text.Json;
using AgentConductor.Application.Responses;
using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;
using AgentConductor.Domain.Interfaces;
using Microsoft.Extensions.Logging;

namespace AgentConductor.Orchestration.Logging;

public sealed class OrchestratorLogger(
    IOrchestratorLogRepository repository,
    ILogger<OrchestratorLogger> logger) : IOrchestratorLogger
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };
    private readonly IOrchestratorLogRepository _repository = repository;
    private readonly ILogger<OrchestratorLogger> _logger = logger;

    public IDecisionLog For(Guid taskId, OrchestrationTraceBuilder? trace) => new DecisionLog(taskId, trace, this);

    /// <summary>Trace event names are stable identifiers the UI can label; decision types map 1:1.</summary>
    public static string TraceEvent(OrchestratorDecisionType decision) => decision switch
    {
        OrchestratorDecisionType.Decomposition => "dynamic_plan",
        OrchestratorDecisionType.CapabilityMatch => "capability_match",
        OrchestratorDecisionType.Routing => "subtask_routed",
        OrchestratorDecisionType.AgentCreated => "agent_created",
        OrchestratorDecisionType.AgentDeduplicated => "agent_deduplicated",
        OrchestratorDecisionType.FallbackAgent => "fallback_agent",
        OrchestratorDecisionType.Verification => "verification",
        OrchestratorDecisionType.Replanning => "replan",
        OrchestratorDecisionType.Aggregation => "aggregation",
        _ => decision.ToString().ToLowerInvariant()
    };

    private sealed class DecisionLog(Guid taskId, OrchestrationTraceBuilder? trace, OrchestratorLogger owner) : IDecisionLog
    {
        public Guid TaskId => taskId;

        public async Task LogAsync(
            OrchestratorDecisionType decision,
            string rationale,
            Guid? subtaskId = null,
            string agentName = "",
            object? payload = null,
            double elapsedMs = 0,
            int inputTokens = 0,
            int outputTokens = 0,
            CancellationToken ct = default)
        {
            string? payloadJson = payload is null ? null : JsonSerializer.Serialize(payload, JsonOptions);

            owner._logger.LogInformation("[Dynamic:{Decision}] {Rationale}", decision, rationale);
            trace?.AddStep(TraceEvent(decision), agentName, rationale, elapsedMs, inputTokens, outputTokens);

            try
            {
                await owner._repository.AddAsync(new OrchestratorLog
                {
                    TaskId = taskId,
                    SubtaskId = subtaskId,
                    DecisionType = decision,
                    Rationale = rationale,
                    PayloadJson = payloadJson
                }, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Losing a log row must never fail the orchestration itself.
                owner._logger.LogWarning(ex, "[Dynamic] Failed to persist OrchestratorLog ({Decision}).", decision);
            }
        }
    }
}
