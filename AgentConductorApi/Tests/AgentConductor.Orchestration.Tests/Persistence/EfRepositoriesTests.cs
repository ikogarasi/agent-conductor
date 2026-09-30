using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;
using AgentConductor.Infrastructure.Persistence;
using AgentConductor.Infrastructure.Persistence.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AgentConductor.Orchestration.Tests.Persistence;

/// <summary>Round-trips the aggregate through EF Core using SQLite in-memory as a stand-in for SQL Server.</summary>
public sealed class EfRepositoriesTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextGate _gate = new();

    public EfRepositoriesTests()
    {
        _connection.Open();
        using var db = CreateContext();
        db.Database.EnsureCreated();
    }

    private AgentConductorDbContext CreateContext() => new(
        new DbContextOptionsBuilder<AgentConductorDbContext>().UseSqlite(_connection).Options);

    [Fact]
    public async Task Task_WithSubtasksAndSteps_RoundTrips()
    {
        var task = new OrchestrationTask { SessionId = "s", OrchestratorName = "O", Description = "d" };
        var a = new Subtask { TaskId = task.Id, Key = "a", Description = "A", RequiredCapabilities = "x", ExpectedOutput = "y" };
        var b = new Subtask { TaskId = task.Id, Key = "b", Description = "B", RequiredCapabilities = "x", ExpectedOutput = "y", DependsOn = [a.Id], Order = 1 };
        task.Subtasks.AddRange([a, b]);

        using (var db = CreateContext())
        {
            var repo = new EfOrchestrationTaskRepository(db, _gate);
            await repo.AddAsync(task);

            a.Status = SubtaskStatus.Succeeded;
            a.Output = "done";
            a.ExecutionSteps.Add(new ExecutionStep { SubtaskId = a.Id, AgentName = "W", Input = "i", Output = "done", Success = true, InputTokens = 3 });
            task.Status = OrchestrationTaskStatus.Completed;
            await repo.SaveAsync(task);
        }

        using (var db = CreateContext())
        {
            var loaded = await new EfOrchestrationTaskRepository(db, _gate).GetByIdAsync(task.Id);
            Assert.NotNull(loaded);
            Assert.Equal(OrchestrationTaskStatus.Completed, loaded.Status);
            Assert.Equal(2, loaded.Subtasks.Count);
            var lb = loaded.Subtasks.Single(s => s.Key == "b");
            Assert.Equal([a.Id], lb.DependsOn);
            var la = loaded.Subtasks.Single(s => s.Key == "a");
            Assert.Equal(SubtaskStatus.Succeeded, la.Status);
            Assert.Equal(3, Assert.Single(la.ExecutionSteps).InputTokens);
        }
    }

    [Fact]
    public async Task DynamicAgents_AreQueriedBySession()
    {
        using var db = CreateContext();
        var repo = new EfAgentDefinitionRepository(db, _gate);
        await repo.AddAsync(new AgentDefinition { Name = "A1", Capabilities = "c", IsDynamicallyCreated = true, SessionId = "s1", Embedding = [0.1f, 0.2f], ToolSet = ["WebSearch"] });
        await repo.AddAsync(new AgentDefinition { Name = "A2", Capabilities = "c", IsDynamicallyCreated = true, SessionId = "s2" });
        await repo.AddAsync(new AgentDefinition { Name = "Static", Capabilities = "c", IsDynamicallyCreated = false, SessionId = "s1" });

        var result = await repo.GetDynamicBySessionAsync("s1");

        var only = Assert.Single(result);
        Assert.Equal("A1", only.Name);
        Assert.Equal([0.1f, 0.2f], only.Embedding);
        Assert.Equal(["WebSearch"], only.ToolSet);
    }

    [Fact]
    public async Task Logs_AreReturnedInOrderForTask()
    {
        using var db = CreateContext();
        var repo = new EfOrchestratorLogRepository(db, _gate);
        var taskId = Guid.NewGuid();
        await repo.AddAsync(new OrchestratorLog { TaskId = taskId, DecisionType = OrchestratorDecisionType.Decomposition, Rationale = "r1", Timestamp = DateTime.UtcNow.AddSeconds(-2) });
        await repo.AddAsync(new OrchestratorLog { TaskId = taskId, DecisionType = OrchestratorDecisionType.Routing, Rationale = "r2", Timestamp = DateTime.UtcNow, PayloadJson = "{}" });
        await repo.AddAsync(new OrchestratorLog { TaskId = Guid.NewGuid(), DecisionType = OrchestratorDecisionType.Routing, Rationale = "other" });

        var logs = await repo.GetByTaskAsync(taskId);

        Assert.Equal(["r1", "r2"], logs.Select(l => l.Rationale));
    }

    public void Dispose()
    {
        _connection.Dispose();
        _gate.Dispose();
    }
}
