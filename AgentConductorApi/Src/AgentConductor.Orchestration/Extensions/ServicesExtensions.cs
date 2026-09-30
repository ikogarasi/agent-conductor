using AgentConductor.Application.Interfaces;
using AgentConductor.Orchestration.Execution;
using AgentConductor.Orchestration.Strategies;
using Microsoft.Extensions.DependencyInjection;

namespace AgentConductor.Orchestration.Extensions;

public static class ServicesExtensions
{
    /// <summary>
    /// Registers the orchestration core. Adding a strategy = one more <see cref="IOrchestrationStrategy"/> registration.
    /// </summary>
    public static IServiceCollection AddOrchestration(this IServiceCollection services)
    {
        services.AddScoped<IAgentInvoker, AgentInvoker>();
        services.AddScoped<IChildAgentBuilder, ChildAgentBuilder>();
        services.AddScoped<IOrchestrationStrategyProvider, OrchestrationStrategyProvider>();

        services.AddScoped<IOrchestrationStrategy, SingleAgentStrategy>();
        services.AddScoped<IOrchestrationStrategy, SequentialStrategy>();
        services.AddScoped<IOrchestrationStrategy, GroupChatStrategy>();

        services.AddScoped<IChatOrchestrator, ChatOrchestrator>();

        return services;
    }
}
