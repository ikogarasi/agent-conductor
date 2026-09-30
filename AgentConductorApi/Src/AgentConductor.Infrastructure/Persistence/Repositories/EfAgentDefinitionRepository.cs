using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace AgentConductor.Infrastructure.Persistence.Repositories;

public sealed class EfAgentDefinitionRepository(
    AgentConductorDbContext _db,
    DbContextGate _gate) : IAgentDefinitionRepository
{
    public async Task AddAsync(AgentDefinition agent, CancellationToken ct = default)
    {
        using var _ = await _gate.EnterAsync(ct);
        _db.Agents.Add(agent);
        await _db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(AgentDefinition agent, CancellationToken ct = default)
    {
        using var _ = await _gate.EnterAsync(ct);
        if (_db.Entry(agent).State == EntityState.Detached)
            _db.Agents.Update(agent);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<AgentDefinition>> GetDynamicBySessionAsync(string sessionId, CancellationToken ct = default)
    {
        using var _ = await _gate.EnterAsync(ct);
        return await _db.Agents
            .Where(a => a.IsDynamicallyCreated && a.SessionId == sessionId)
            .OrderBy(a => a.CreatedAt)
            .ToListAsync(ct);
    }
}
