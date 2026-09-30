using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace AgentConductor.Infrastructure.Persistence.Repositories;

public sealed class EfOrchestrationTaskRepository(
    AgentConductorDbContext _db,
    DbContextGate _gate) : IOrchestrationTaskRepository
{
    public async Task AddAsync(OrchestrationTask task, CancellationToken ct = default)
    {
        using var _ = await _gate.EnterAsync(ct);
        _db.Tasks.Add(task);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<OrchestrationTask?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        using var _ = await _gate.EnterAsync(ct);
        return await _db.Tasks
            .Include(t => t.Subtasks)
            .ThenInclude(s => s.ExecutionSteps)
            .AsSplitQuery()
            .FirstOrDefaultAsync(t => t.Id == id, ct);
    }

    public async Task SaveAsync(OrchestrationTask task, CancellationToken ct = default)
    {
        using var _ = await _gate.EnterAsync(ct);

        // The aggregate is tracked after AddAsync/GetByIdAsync; new subtasks or steps appended to the
        // navigation collections are discovered by change tracking. Attach covers detached instances.
        if (_db.Entry(task).State == EntityState.Detached)
            _db.Tasks.Update(task);

        await _db.SaveChangesAsync(ct);
    }
}
