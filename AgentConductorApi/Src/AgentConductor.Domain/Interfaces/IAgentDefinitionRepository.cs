using AgentConductor.Domain.Entities;

namespace AgentConductor.Domain.Interfaces;

public interface IAgentDefinitionRepository
{
    Task AddAsync(AgentDefinition agent, CancellationToken ct = default);

    Task UpdateAsync(AgentDefinition agent, CancellationToken ct = default);

    /// <summary>Dynamically created agents that belong to the given session.</summary>
    Task<IReadOnlyList<AgentDefinition>> GetDynamicBySessionAsync(string sessionId, CancellationToken ct = default);
}
