using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Requests;
using AgentConductor.Application.Responses;
using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Interfaces;
using Microsoft.SemanticKernel.Agents;

namespace AgentConductor.Orchestration.Execution;

/// <summary>
/// Builds <see cref="ChatCompletionAgent"/> instances from YAML agent configs. Shared by every strategy
/// that works with a statically configured agent list.
/// </summary>
public interface IChildAgentBuilder
{
    Task<ChatCompletionAgent> BuildAsync(AgentConfig config, OrchestrationTraceBuilder? trace);

    Task<List<ChatCompletionAgent>> BuildChildrenAsync(AgentConfig parent, OrchestrationTraceBuilder? trace);
}

public sealed class ChildAgentBuilder(
    IAgentConfigProvider _configProvider,
    IAgentFactory _agentFactory) : IChildAgentBuilder
{
    public async Task<ChatCompletionAgent> BuildAsync(AgentConfig config, OrchestrationTraceBuilder? trace)
    {
        trace?.BeginStep();
        ChatCompletionAgent agent = await _agentFactory.CreateAgent(ToRequest(config));
        trace?.AddStep("agent_created", config.Name,
            $"Vendor={config.Vendor}, Model={config.ModelName}, Plugins=[{string.Join(", ", config.Plugins.Select(p => p.Name))}]");
        return agent;
    }

    public async Task<List<ChatCompletionAgent>> BuildChildrenAsync(AgentConfig parent, OrchestrationTraceBuilder? trace)
    {
        if (parent.Agents is not { Length: > 0 })
            throw new InvalidOperationException($"Multi-agent '{parent.Name}' has no child agents configured.");

        var agents = new List<ChatCompletionAgent>(parent.Agents.Length);
        foreach (string childName in parent.Agents)
            agents.Add(await BuildAsync(_configProvider.GetByName(childName), trace));

        return agents;
    }

    public static AgentCreationRequest ToRequest(AgentConfig config) => new(
        config.Name,
        config.Vendor,
        config.ModelName,
        config.Instructions,
        config.Plugins.Cast<IPluginConfig>().ToList());
}
