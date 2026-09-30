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

        // Subtasks/steps appended during a run carry pre-assigned Guid keys, so change tracking would treat them
        // as Modified (UPDATE of a missing row). Mark untracked children as Added explicitly.
        _db.ChangeTracker.AutoDetectChangesEnabled = false;
        try
        {
            if (_db.Entry(task).State == EntityState.Detached)
            {
                _db.Tasks.Update(task);
            }
            else
            {
                foreach (var subtask in task.Subtasks)
                {
                    if (_db.Entry(subtask).State == EntityState.Detached)
                        _db.Subtasks.Add(subtask);

                    foreach (var step in subtask.ExecutionSteps)
                    {
                        if (_db.Entry(step).State == EntityState.Detached)
                            _db.ExecutionSteps.Add(step);
                    }
                }
            }

            _db.ChangeTracker.DetectChanges();
            await _db.SaveChangesAsync(ct);
        }
        finally
        {
            _db.ChangeTracker.AutoDetectChangesEnabled = true;
        }
    }
}
