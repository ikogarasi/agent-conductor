using System.Text.Json;
using AgentConductor.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AgentConductor.Infrastructure.Persistence;

public class AgentConductorDbContext(DbContextOptions<AgentConductorDbContext> options) : DbContext(options)
{
    public DbSet<OrchestrationTask> Tasks => Set<OrchestrationTask>();
    public DbSet<Subtask> Subtasks => Set<Subtask>();
    public DbSet<ExecutionStep> ExecutionSteps => Set<ExecutionStep>();
    public DbSet<AgentDefinition> Agents => Set<AgentDefinition>();
    public DbSet<OrchestratorLog> OrchestratorLogs => Set<OrchestratorLog>();

    // Keys are assigned in code (Guid.NewGuid()), never by the database. Declaring that matters: without it, EF treats an
    // entity added to a tracked parent's collection (a new Subtask, ExecutionStep ...) as already existing and issues an
    // UPDATE that affects 0 rows (DbUpdateConcurrencyException) instead of an INSERT.
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OrchestrationTask>(b =>
        {
            b.ToTable("Tasks");
            b.HasKey(t => t.Id);
            b.Property(t => t.Id).ValueGeneratedNever();
            b.Property(t => t.SessionId).HasMaxLength(64);
            b.Property(t => t.OrchestratorName).HasMaxLength(128);
            b.Property(t => t.Strategy).HasMaxLength(32);
            b.Property(t => t.Status).HasConversion<string>().HasMaxLength(32);
            b.HasMany(t => t.Subtasks).WithOne().HasForeignKey(s => s.TaskId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(t => t.SessionId);
        });

        modelBuilder.Entity<Subtask>(b =>
        {
            b.ToTable("Subtasks");
            b.HasKey(s => s.Id);
            b.Property(s => s.Id).ValueGeneratedNever();
            b.Property(s => s.Key).HasMaxLength(32);
            b.Property(s => s.Status).HasConversion<string>().HasMaxLength(32);
            b.Property(s => s.AssignedAgentName).HasMaxLength(128);
            b.Property(s => s.DependsOn).HasConversion(JsonConverter<List<Guid>>(), JsonComparer<List<Guid>>());
            b.Property(s => s.OutputFields).HasConversion(JsonConverter<List<string>>(), JsonComparer<List<string>>());
            b.Property(s => s.VerificationCriteria).HasConversion(JsonConverter<List<string>>(), JsonComparer<List<string>>());
            b.HasMany(s => s.ExecutionSteps).WithOne().HasForeignKey(e => e.SubtaskId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ExecutionStep>(b =>
        {
            b.ToTable("ExecutionSteps");
            b.HasKey(e => e.Id);
            b.Property(e => e.Id).ValueGeneratedNever();
            b.Property(e => e.AgentName).HasMaxLength(128);
        });

        modelBuilder.Entity<AgentDefinition>(b =>
        {
            b.ToTable("Agents");
            b.HasKey(a => a.Id);
            b.Property(a => a.Id).ValueGeneratedNever();
            b.Property(a => a.Name).HasMaxLength(128);
            b.Property(a => a.Vendor).HasMaxLength(64);
            b.Property(a => a.ModelName).HasMaxLength(128);
            b.Property(a => a.SessionId).HasMaxLength(64);
            b.Property(a => a.Tags).HasConversion(JsonConverter<List<string>>(), JsonComparer<List<string>>());
            b.Property(a => a.ToolSet).HasConversion(JsonConverter<List<string>>(), JsonComparer<List<string>>());
            b.Property(a => a.Embedding).HasConversion(JsonConverter<float[]>(), JsonComparer<float[]>());
            b.Ignore(a => a.CapabilityText);
            b.HasIndex(a => a.SessionId);
        });

        modelBuilder.Entity<OrchestratorLog>(b =>
        {
            b.ToTable("OrchestratorLogs");
            b.HasKey(l => l.Id);
            b.Property(l => l.Id).ValueGeneratedNever();
            b.Property(l => l.DecisionType).HasConversion<string>().HasMaxLength(32);
            b.HasIndex(l => l.TaskId);
        });
    }

    // Collections are stored as JSON text: simple, provider-agnostic, and never queried relationally.
    private static ValueConverter<T, string> JsonConverter<T>() where T : class => new(
        v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
        v => JsonSerializer.Deserialize<T>(v, (JsonSerializerOptions?)null)!);

    private static ValueComparer<T> JsonComparer<T>() where T : class => new(
        (a, b) => JsonSerializer.Serialize(a, (JsonSerializerOptions?)null) == JsonSerializer.Serialize(b, (JsonSerializerOptions?)null),
        v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null).GetHashCode(),
        v => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(v, (JsonSerializerOptions?)null), (JsonSerializerOptions?)null)!);
}
