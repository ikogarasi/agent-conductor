using System.Collections.Concurrent;
using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Interfaces;

namespace AgentConductor.Infrastructure.Persistence.InMemory;

/// <summary>
/// Process-local store used when no connection string is configured (demo / tests).
/// Registered as a singleton so tasks survive across requests within one process.
/// </summary>
public sealed class InMemoryOrchestrationStore
{
    public ConcurrentDictionary<Guid, OrchestrationTask> Tasks { get; } = new();
    public ConcurrentDictionary<Guid, AgentDefinition> Agents { get; } = new();
    public ConcurrentBag<OrchestratorLog> Logs { get; } = [];
}

public sealed class InMemoryOrchestrationTaskRepository(InMemoryOrchestrationStore _store) : IOrchestrationTaskRepository
{
    public Task AddAsync(OrchestrationTask task, CancellationToken ct = default)
    {
        _store.Tasks[task.Id] = task;
        return Task.CompletedTask;
    }

    public Task<OrchestrationTask?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        Task.FromResult(_store.Tasks.GetValueOrDefault(id));

    public Task SaveAsync(OrchestrationTask task, CancellationToken ct = default)
    {
        _store.Tasks[task.Id] = task;
        return Task.CompletedTask;
    }
}

public sealed class InMemoryAgentDefinitionRepository(InMemoryOrchestrationStore _store) : IAgentDefinitionRepository
{
    public Task AddAsync(AgentDefinition agent, CancellationToken ct = default)
    {
        _store.Agents[agent.Id] = agent;
        return Task.CompletedTask;
    }

    public Task UpdateAsync(AgentDefinition agent, CancellationToken ct = default)
    {
        _store.Agents[agent.Id] = agent;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<AgentDefinition>> GetDynamicBySessionAsync(string sessionId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AgentDefinition>>(_store.Agents.Values
            .Where(a => a.IsDynamicallyCreated && a.SessionId == sessionId)
            .OrderBy(a => a.CreatedAt)
            .ToList());
}

public sealed class InMemoryOrchestratorLogRepository(InMemoryOrchestrationStore _store) : IOrchestratorLogRepository
{
    public Task AddAsync(OrchestratorLog log, CancellationToken ct = default)
    {
        _store.Logs.Add(log);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<OrchestratorLog>> GetByTaskAsync(Guid taskId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<OrchestratorLog>>(_store.Logs
            .Where(l => l.TaskId == taskId)
            .OrderBy(l => l.Timestamp)
            .ToList());
}
