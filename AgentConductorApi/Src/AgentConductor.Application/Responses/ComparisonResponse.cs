namespace AgentConductor.Application.Responses;

/// <summary>Result of running one task under several orchestration strategies (FR-09).</summary>
public record ComparisonResponse(
    string Message,
    string? Scenario,
    IReadOnlyList<ComparisonRun> Runs);

/// <summary>
/// Metrics of a single strategy run. <see cref="LlmCalls"/> counts every model round-trip of the run, including
/// the orchestrator's own planner / factory / aggregation / judge / selector calls; token totals include that overhead.
/// </summary>
public record ComparisonRun(
    string AgentName,
    string Strategy,
    bool Success,
    string? Error,
    double ElapsedMs,
    int LlmCalls,
    int InputTokens,
    int OutputTokens,
    int TotalTokens,
    int MessageCount,
    string FinalAnswer,
    Guid? TaskId,
    DynamicRunDetails? Dynamic);

/// <summary>Extra figures only the Dynamic strategy has: the plan, re-planning and agent-pool activity.</summary>
public record DynamicRunDetails(
    string TaskStatus,
    int Subtasks,
    int Replans,
    int AgentsCreated,
    int AgentsDeduplicated,
    int FallbackRoutings);
