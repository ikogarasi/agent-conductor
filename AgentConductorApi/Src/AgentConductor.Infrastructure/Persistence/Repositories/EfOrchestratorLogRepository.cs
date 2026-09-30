using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace AgentConductor.Infrastructure.Persistence.Repositories;

public sealed class EfOrchestratorLogRepository(
    AgentConductorDbContext _db,
    DbContextGate _gate) : IOrchestratorLogRepository
{
    public async Task AddAsync(OrchestratorLog log, CancellationToken ct = default)
    {
        using var _ = await _gate.EnterAsync(ct);
        _db.OrchestratorLogs.Add(log);
        // Logs are flushed immediately so a crash mid-task still leaves the decision trail behind.
        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<OrchestratorLog>> GetByTaskAsync(Guid taskId, CancellationToken ct = default)
    {
        using var _ = await _gate.EnterAsync(ct);
        return await _db.OrchestratorLogs
            .Where(l => l.TaskId == taskId)
            .OrderBy(l => l.Timestamp)
            .ToListAsync(ct);
    }
}
