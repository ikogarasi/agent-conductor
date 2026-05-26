using AgentConductor.Application.Features.Abstractions.Messaging;
using AgentConductor.Application.Responses;

namespace AgentConductor.Application.Features.Commands;

public record InvokeOrchestrationCommand(
    string AgentName,
    string Message,
    string SessionId,
    bool Verbose = false) : ICommand<OrchestrationResponse>;
