namespace AgentConductor.Application.Requests;

public record OrchestrationRequest(
    string AgentName,
    string Message,
    string SessionId = null,
    bool Verbose = false);
