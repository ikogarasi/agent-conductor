using AgentConductor.Application.Requests;
using Microsoft.SemanticKernel.Agents;

namespace AgentConductor.Application.Interfaces;

public interface IAgentFactory
{
    Task<ChatCompletionAgent> CreateAgent(AgentCreationRequest request);
}
