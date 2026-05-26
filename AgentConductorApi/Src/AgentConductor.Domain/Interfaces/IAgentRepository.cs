using AgentConductor.Domain.Entities;

namespace AgentConductor.Domain.Interfaces;

public interface IAgentRepository
{
    Task<Agent?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Agent>> GetAllAsync(CancellationToken cancellationToken = default);

    Task AddAsync(Agent agent, CancellationToken cancellationToken = default);

    Task UpdateAsync(Agent agent, CancellationToken cancellationToken = default);

    Task DeleteAsync(int id, CancellationToken cancellationToken = default);
}
