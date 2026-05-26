namespace AgentConductor.Application.Responses;

public record OrchestrationTrace(
    string OrchestratorName,
    string Strategy,
    List<TraceStep> Steps,
    TraceMetrics Metrics);

public record TraceStep(
    int Order,
    string EventType,
    string AgentName,
    string Detail,
    double ElapsedMs,
    DateTime Timestamp,
    int InputTokens = 0,
    int OutputTokens = 0);

public record TraceMetrics(
    double TotalElapsedMs,
    int TotalSteps,
    int AgentsInvolved,
    Dictionary<string, double> PerAgentMs,
    TokenUsageSummary TokenUsage);

public record TokenUsageSummary(
    int TotalInputTokens,
    int TotalOutputTokens,
    int TotalTokens,
    Dictionary<string, AgentTokenUsage> PerAgent);

public record AgentTokenUsage(
    int InputTokens,
    int OutputTokens,
    int TotalTokens);
