using AgentConductor.Domain.Entities;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Agents.Orchestration.GroupChat;

namespace AgentConductor.Application.Interfaces;

public interface IOrchestrationStrategyProvider
{
    GroupChatManager Resolve(AgentConfig config, Kernel kernel);
}
