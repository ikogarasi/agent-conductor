using AgentConductor.Domain.Entities;

namespace AgentConductor.Application.Interfaces;

public interface IAgentConfigProvider
{
    AgentConfig GetByName(string name);
    IReadOnlyDictionary<string, AgentConfig> GetAll();
}
