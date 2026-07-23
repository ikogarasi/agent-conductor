using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Plugins.Interfaces;
using AgentConductor.Application.Plugins.Registry;
using AgentConductor.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AgentConductor.Infrastructure.Extensions;

public static class ServicesExtensions
{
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
        services.AddScoped<IOrchestrationStrategyProvider, OrchestrationStrategyProvider>();
        services.AddScoped<IDecompositionEngine, DecompositionEngine>();
        services.AddScoped<IDynamicAgentFactory, DynamicAgentFactory>();
        services.AddScoped<IChatOrchestrator, ChatOrchestrator>();
        services.AddScoped<ITraceFileWriter, TraceFileWriter>();

        return services;
    }
}
