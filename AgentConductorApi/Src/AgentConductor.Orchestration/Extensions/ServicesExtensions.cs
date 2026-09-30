using AgentConductor.Application.Interfaces;
using AgentConductor.Orchestration.Execution;
using AgentConductor.Orchestration.Factory;
using AgentConductor.Orchestration.Llm;
using AgentConductor.Orchestration.Logging;
using AgentConductor.Orchestration.Matching;
using AgentConductor.Orchestration.Planning;
using AgentConductor.Orchestration.Registry;
using AgentConductor.Orchestration.Routing;
using AgentConductor.Orchestration.Strategies;
using AgentConductor.Orchestration.Tools;
using AgentConductor.Orchestration.Verification;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AgentConductor.Orchestration.Extensions;

public static class ServicesExtensions
{
    /// <summary>
    /// Registers the orchestration core. Adding a strategy = one more <see cref="IOrchestrationStrategy"/> registration.
    /// The embedding service is registered by the host (Infrastructure) since it depends on provider SDKs.
    /// </summary>
    public static IServiceCollection AddOrchestration(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<DynamicOrchestrationOptions>(configuration.GetSection(DynamicOrchestrationOptions.SectionName));

        services.AddScoped<IAgentInvoker, AgentInvoker>();
        services.AddScoped<IChildAgentBuilder, ChildAgentBuilder>();
        services.AddScoped<IOrchestrationStrategyProvider, OrchestrationStrategyProvider>();

        services.AddScoped<IOrchestrationStrategy, SingleAgentStrategy>();
        services.AddScoped<IOrchestrationStrategy, SequentialStrategy>();
        services.AddScoped<IOrchestrationStrategy, GroupChatStrategy>();
        services.AddScoped<IOrchestrationStrategy, DynamicOrchestrationStrategy>();

        // Dynamic strategy components
        services.AddSingleton<IPluginCatalog, ReflectionPluginCatalog>();
        services.AddScoped<IStructuredLlmClient, SemanticKernelLlmClient>();
        services.AddScoped<ITaskPlanner, LlmTaskPlanner>();
        services.AddScoped<IAgentRegistry, AgentRegistry>();
        services.AddScoped<IAgentCapabilityMatcher, EmbeddingCapabilityMatcher>();
        services.AddScoped<AgentSpecValidator>();
        services.AddScoped<IDynamicAgentFactory, DynamicAgentFactory>();
        services.AddScoped<IDynamicRouter, DynamicRouter>();
        services.AddScoped<ISubtaskExecutor, SubtaskExecutor>();
        services.AddScoped<ISubtaskVerifier, CompositeVerifier>();
        services.AddScoped<IOrchestratorLogger, OrchestratorLogger>();

        services.AddScoped<IChatOrchestrator, ChatOrchestrator>();

        return services;
    }
}
