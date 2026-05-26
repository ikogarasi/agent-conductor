using AgentConductor.Application.Requests;
using AgentConductor.Application.Responses;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AgentConductor.Application.Interfaces
{
    public interface IChatOrchestrator
    {
        Task<ChatMessageContent[]> OrchestrateAsync(
            AgentCreationRequest request,
            ChatHistory history,
            CancellationToken ct,
            OrchestrationTraceBuilder? trace = null);
    }
}
