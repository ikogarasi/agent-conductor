using System.Collections.Concurrent;
using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Requests;
using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.Agents;
using AgentDefinition = AgentConductor.Domain.Entities.AgentDefinition;

namespace AgentConductor.Orchestration.Registry;

public sealed class AgentRegistry(
    IAgentConfigProvider _configProvider,
    IAgentFactory _agentFactory,
    IEmbeddingService _embeddings,
    IAgentDefinitionRepository _repository,
    ILogger<AgentRegistry> _logger) : IAgentRegistry
{
    private readonly List<AgentDefinition> _agents = [];
    private readonly ConcurrentDictionary<Guid, Lazy<Task<ChatCompletionAgent>>> _liveAgents = new();
    private readonly object _sync = new();
    private int _createdThisRun;

    public IReadOnlyList<AgentDefinition> Agents
    {
        get { lock (_sync) return _agents.ToList(); }
    }

    public int DynamicAgentsCreatedThisRun => _createdThisRun;

    public async Task InitializeAsync(AgentConfig orchestrator, string sessionId, CancellationToken ct)
    {
        var seeded = new List<AgentDefinition>();

        foreach (string name in orchestrator.Agents.Distinct(StringComparer.OrdinalIgnoreCase))
            seeded.Add(FromConfig(_configProvider.GetByName(name)));

        if (!string.IsNullOrWhiteSpace(orchestrator.FallbackAgent) &&
            !seeded.Any(a => a.Name.Equals(orchestrator.FallbackAgent, StringComparison.OrdinalIgnoreCase)))
            seeded.Add(FromConfig(_configProvider.GetByName(orchestrator.FallbackAgent)));

        // Static agents are embedded on every run: config is the source of truth and may have changed.
        var vectors = await _embeddings.EmbedManyAsync(seeded.Select(a => a.CapabilityText).ToList(), ct);
        for (int i = 0; i < seeded.Count; i++)
            seeded[i].Embedding = vectors[i];

        var dynamic = await _repository.GetDynamicBySessionAsync(sessionId, ct);
        foreach (var agent in dynamic)
        {
            if (agent.Embedding.Length == 0)
                agent.Embedding = await _embeddings.EmbedAsync(agent.CapabilityText, ct);
        }

        lock (_sync)
        {
            _agents.Clear();
            _agents.AddRange(seeded);
            _agents.AddRange(dynamic.Where(d => !_agents.Any(a => a.Name.Equals(d.Name, StringComparison.OrdinalIgnoreCase))));
        }

        _logger.LogInformation("[Registry] Pool initialised with {Static} static and {Dynamic} session agent(s).",
            seeded.Count, dynamic.Count);
    }

    public AgentDefinition? FindByName(string name)
    {
        lock (_sync)
            return _agents.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<AgentDefinition> RegisterAsync(AgentDefinition definition, CancellationToken ct)
    {
        if (definition.Embedding.Length == 0)
            definition.Embedding = await _embeddings.EmbedAsync(definition.CapabilityText, ct);

        if (definition.IsDynamicallyCreated)
        {
            await _repository.AddAsync(definition, ct);
            Interlocked.Increment(ref _createdThisRun);
        }

        lock (_sync)
            _agents.Add(definition);

        _logger.LogInformation("[Registry] Registered agent '{Name}' (dynamic={Dynamic}, tools=[{Tools}]).",
            definition.Name, definition.IsDynamicallyCreated, string.Join(", ", definition.ToolSet));
        return definition;
    }

    public async Task UpdateAsync(AgentDefinition definition, CancellationToken ct)
    {
        definition.Embedding = await _embeddings.EmbedAsync(definition.CapabilityText, ct);

        if (definition.IsDynamicallyCreated)
            await _repository.UpdateAsync(definition, ct);

        // Instructions/tools changed: drop the cached live agent so the next call rebuilds it.
        _liveAgents.TryRemove(definition.Id, out _);
    }

    public Task<ChatCompletionAgent> GetOrCreateAgentAsync(AgentDefinition definition, CancellationToken ct) =>
        _liveAgents.GetOrAdd(definition.Id, _ => new Lazy<Task<ChatCompletionAgent>>(() =>
            _agentFactory.CreateAgent(new AgentCreationRequest(
                definition.Name,
                definition.Vendor,
                definition.ModelName,
                definition.Instructions,
                definition.ToolSet.Select(t => (Domain.Interfaces.IPluginConfig)new PluginConfig { Name = t }).ToList())))).Value;

    /// <summary>Static YAML agent to pool entry. Capabilities default to the instructions when not declared.</summary>
    public static AgentDefinition FromConfig(AgentConfig config) => new()
    {
        Name = config.Name,
        Capabilities = string.IsNullOrWhiteSpace(config.Capabilities) ? config.Instructions : config.Capabilities,
        Instructions = config.Instructions,
        ToolSet = config.Plugins.Select(p => p.Name).ToList(),
        Vendor = config.Vendor,
        ModelName = config.ModelName,
        IsDynamicallyCreated = false
    };
}
