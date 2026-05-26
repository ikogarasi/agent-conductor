using AgentConductor.Application.Interfaces;
using AgentConductor.Domain.Entities;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace AgentConductor.Infrastructure;

public class YamlAgentConfigProvider : IAgentConfigProvider
{
    private readonly Dictionary<string, AgentConfig> _agents = new(StringComparer.OrdinalIgnoreCase);

    public YamlAgentConfigProvider(string yamlPath)
    {
        if (!File.Exists(yamlPath))
            throw new FileNotFoundException($"Agent config file not found: {yamlPath}", yamlPath);

        var deserializer = new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .IgnoreUnmatchedProperties()
            .Build();

        string yaml = File.ReadAllText(yamlPath);
        var root = deserializer.Deserialize<AgentsConfigRoot>(yaml);

        foreach (AgentConfig agent in root.Agents)
        {
            _agents[agent.Name] = agent;
        }
    }

    public AgentConfig GetByName(string name) =>
        _agents.TryGetValue(name, out var config)
            ? config
            : throw new KeyNotFoundException($"Agent '{name}' was not found in configuration.");

    public IReadOnlyDictionary<string, AgentConfig> GetAll() => _agents;
}

internal class AgentsConfigRoot
{
    public List<AgentConfig> Agents { get; set; } = [];
}
