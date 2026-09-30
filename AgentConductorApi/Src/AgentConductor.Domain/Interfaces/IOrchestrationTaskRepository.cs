using AgentConductor.Domain.Entities;

namespace AgentConductor.Domain.Interfaces;

/// <summary>Persistence for the <see cref="OrchestrationTask"/> aggregate (task + subtasks + execution steps).</summary>
public interface IOrchestrationTaskRepository
{
    Task AddAsync(OrchestrationTask task, CancellationToken ct = default);

    /// <summary>Loads the aggregate with subtasks and their execution steps.</summary>
    Task<OrchestrationTask?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Persists the current in-memory state of an aggregate previously added or loaded.</summary>
    Task SaveAsync(OrchestrationTask task, CancellationToken ct = default);
}
