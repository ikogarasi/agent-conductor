using AgentConductor.Application.Responses;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AgentConductor.Application.Interfaces;

public interface IChatOrchestrator
{
    Task<ChatOrchestrationResult> OrchestrateAsync(
        string agentName,
        string sessionId,
        ChatHistory history,
        CancellationToken ct,
        OrchestrationTraceBuilder? trace = null);
}

public sealed record ChatOrchestrationResult(
    ChatMessageContent[] Messages,
    Guid? TaskId = null);
