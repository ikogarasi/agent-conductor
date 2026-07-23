using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Requests;
using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.Agents;

namespace AgentConductor.Infrastructure;

/// <summary>
/// Converts dynamically generated <see cref="DynamicAgentProfile"/>s into live <see cref="ChatCompletionAgent"/> instances
/// by delegating to the existing <see cref="IAgentFactory"/>.
/// </summary>
public class DynamicAgentFactory(
    IAgentFactory _agentFactory,
    ILogger<DynamicAgentFactory> _logger) : IDynamicAgentFactory
{
    public async Task<IReadOnlyList<ChatCompletionAgent>> CreateAgentsAsync(
        IReadOnlyList<DynamicAgentProfile> profiles,
        string defaultVendor,
        string defaultModel,
        CancellationToken ct = default)
    {
        var agents = new List<ChatCompletionAgent>(profiles.Count);

        foreach (DynamicAgentProfile profile in profiles)
        {
            _logger.LogInformation(
                "[DynamicAgentFactory] Creating agent '{RoleName}' with {PluginCount} plugin(s): [{Plugins}].",
                profile.RoleName,
                profile.RequiredPlugins.Count,
                string.Join(", ", profile.RequiredPlugins));

            // Map plugin names to PluginConfig instances
            IReadOnlyCollection<IPluginConfig> plugins = profile.RequiredPlugins
                .Select(name => (IPluginConfig)new PluginConfig { Name = name })
                .ToList();

            var request = new AgentCreationRequest(
                profile.RoleName,
                defaultVendor,
                defaultModel,
                profile.SystemInstructions,
                plugins);

            ChatCompletionAgent agent = await _agentFactory.CreateAgent(request);
            agents.Add(agent);

            _logger.LogDebug("[DynamicAgentFactory] Agent '{RoleName}' created successfully.", profile.RoleName);
        }

        return agents;
    }
}
