namespace AgentConductor.Application.Requests;

public record OrchestrationRequest(
    string AgentName,
    string Message,
    string SessionId = null,
    bool Verbose = false);

/// <summary>Body of <c>POST /api/Orchestration/Compare</c>: give a <see cref="Scenario"/> or an explicit agent list.</summary>
public record CompareRequest(
    string Message,
    string? Scenario = null,
    string[]? AgentNames = null);
