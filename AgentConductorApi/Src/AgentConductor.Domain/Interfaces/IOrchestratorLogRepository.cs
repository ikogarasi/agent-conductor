using AgentConductor.Domain.Entities;

namespace AgentConductor.Domain.Interfaces;

public interface IOrchestratorLogRepository
{
    Task AddAsync(OrchestratorLog log, CancellationToken ct = default);

    Task<IReadOnlyList<OrchestratorLog>> GetByTaskAsync(Guid taskId, CancellationToken ct = default);
}
