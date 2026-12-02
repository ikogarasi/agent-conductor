using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Plugins.Interfaces;
using AgentConductor.Application.Plugins.Registry;
using AgentConductor.Domain.Interfaces;
using AgentConductor.Infrastructure.Embeddings;
using AgentConductor.Infrastructure.Persistence;
using AgentConductor.Infrastructure.Persistence.InMemory;
using AgentConductor.Infrastructure.Persistence.Repositories;
using AgentConductor.Orchestration.Embeddings;
using AgentConductor.Orchestration.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AgentConductor.Infrastructure.Extensions;

public static class ServicesExtensions
{
    public const string ConnectionStringName = "AgentConductor";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        string yamlPath = configuration["AgentConfig:YamlPath"] ?? "agents-config.yaml";

        if (!Path.IsPathRooted(yamlPath))
            yamlPath = Path.Combine(AppContext.BaseDirectory, yamlPath);

        services.AddSingleton<IAgentConfigProvider>(new YamlAgentConfigProvider(yamlPath));
        services.AddSingleton<IChatSessionStore, InMemoryChatSessionStore>();
        services.AddScoped<IPluginRegistry, PluginRegistry>();
        services.AddScoped<IGeneratedFileCollector, GeneratedFileCollector>();
        services.AddScoped<IKernelFactory, KernelFactory>();
        services.AddScoped<IAgentFactory, AgentFactory>();
        services.AddScoped<ITraceFileWriter, TraceFileWriter>();

        services.AddPersistence(configuration);
        services.AddEmbeddings(configuration);
        services.AddOrchestration(configuration);

        return services;
    }

    /// <summary>
    /// Provider-backed embeddings when <c>Embeddings:Vendor</c> is set and that vendor has credentials; otherwise
    /// the offline hashing embedding so the Dynamic strategy still runs (with weaker matching) on a bare machine.
    /// </summary>
    public static IServiceCollection AddEmbeddings(this IServiceCollection services, IConfiguration configuration)
    {
        if (HasEmbeddingProvider(configuration))
            services.AddSingleton<IEmbeddingService, SemanticKernelEmbeddingService>();
        else
            services.AddSingleton<IEmbeddingService, LocalHashEmbeddingService>();

        return services;
    }

    public static bool HasEmbeddingProvider(IConfiguration configuration)
    {
        string? vendor = configuration[$"{SemanticKernelEmbeddingService.SectionName}:Vendor"];
        if (string.IsNullOrWhiteSpace(vendor)) return false;

        // Ollama needs no key; every other supported vendor needs an API key in AiVendors.
        return vendor == "Ollama" || !string.IsNullOrWhiteSpace(configuration[$"AiVendors:{vendor}:ApiKey"]);
    }

    /// <summary>
    /// SQL Server via EF Core when <c>ConnectionStrings:AgentConductor</c> is set (env var / user secrets),
    /// otherwise a process-local in-memory store so the static strategies keep working without a database.
    /// </summary>
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        string? connectionString = configuration.GetConnectionString(ConnectionStringName);

        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            // The provider is chosen explicitly (Persistence:Provider = SqlServer | Sqlite); SQL Server is the default.
            services.AddDbContext<AgentConductorDbContext>(o =>
            {
                if (UsesSqlite(configuration))
                    o.UseSqlite(connectionString);
                else
                    o.UseSqlServer(connectionString);
            });
            services.AddScoped<DbContextGate>();
            services.AddScoped<IOrchestrationTaskRepository, EfOrchestrationTaskRepository>();
            services.AddScoped<IAgentDefinitionRepository, EfAgentDefinitionRepository>();
            services.AddScoped<IOrchestratorLogRepository, EfOrchestratorLogRepository>();
        }
        else
        {
            services.AddSingleton<InMemoryOrchestrationStore>();
            services.AddScoped<IOrchestrationTaskRepository, InMemoryOrchestrationTaskRepository>();
            services.AddScoped<IAgentDefinitionRepository, InMemoryAgentDefinitionRepository>();
            services.AddScoped<IOrchestratorLogRepository, InMemoryOrchestratorLogRepository>();
        }

        return services;
    }

    /// <summary>True when a database (SQL Server or SQLite) is configured; otherwise the in-memory store is used.</summary>
    public static bool UsesDatabase(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration.GetConnectionString(ConnectionStringName));

    /// <summary>True when <c>Persistence:Provider</c> selects SQLite instead of SQL Server.</summary>
    public static bool UsesSqlite(IConfiguration configuration) =>
        string.Equals(configuration["Persistence:Provider"], "Sqlite", StringComparison.OrdinalIgnoreCase);
}
