using System.Text;
using System.Text.Json;
using AgentConductor.Application.Interfaces;
using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration.Llm;
using AgentConductor.Orchestration.Matching;
using AgentConductor.Orchestration.Tools;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AgentConductor.Orchestration.Factory;

/// <summary>
/// Synthesis pipeline: budget check -> spec generation (meta-agent) -> construction-time verification with targeted
/// regeneration -> semantic dedup against the pool -> registration. Serialized so that two parallel subtasks cannot
/// both slip past the budget or create twins.
/// </summary>
public sealed class DynamicAgentFactory(
    IStructuredLlmClient _llm,
    IPluginCatalog _catalog,
    IEmbeddingService _embeddings,
    IAgentCapabilityMatcher _matcher,
    AgentSpecValidator _validator,
    IOptions<DynamicOrchestrationOptions> _options,
    ILogger<DynamicAgentFactory> _logger) : IDynamicAgentFactory
{
    private const string SystemPrompt = """
        You design specialised AI agents for a multi-agent system. Given a subtask no existing agent can handle,
        you write the profile of a new narrow specialist. Respond with ONLY a JSON object.
        """;

    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<FactoryResult> TryCreateAsync(DynamicAgentRequest request, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return await CreateCoreAsync(request, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<FactoryResult> CreateCoreAsync(DynamicAgentRequest request, CancellationToken ct)
    {
        var options = _options.Value;
        var registry = request.Registry;

        if (registry.DynamicAgentsCreatedThisRun >= options.MaxDynamicAgentsPerTask)
            return Fallback(request, $"Dynamic agent budget exhausted ({registry.DynamicAgentsCreatedThisRun}/{options.MaxDynamicAgentsPerTask}).");

        var existing = registry.Agents;
        AgentSpecification? spec = await _llm.CompleteJsonAsync<AgentSpecification>(
            request.Target, SystemPrompt, BuildPrompt(request, existing), ct);

        if (spec is null)
            return Fallback(request, "Meta-agent returned no usable specification.");

        SpecValidation validation = _validator.Validate(spec, existing);
        if (!validation.IsValid)
        {
            _logger.LogInformation("[Factory] Spec for '{Key}' invalid ({Fields}); regenerating those fields.",
                request.Subtask.Key, string.Join(", ", validation.InvalidFields));

            spec = await RegenerateAsync(request, spec, validation, existing, ct) ?? spec;
            validation = _validator.Validate(spec, existing);
            if (!validation.IsValid)
            {
                spec = _validator.Repair(spec, existing);
                validation = _validator.Validate(spec, existing);
            }
        }

        if (!validation.IsValid)
            return Fallback(request, "Specification failed verification: " + string.Join(" ", validation.Errors));

        // Semantic dedup: a differently worded twin of an existing agent must not enter the pool.
        float[] specVector = await _embeddings.EmbedAsync(spec.CapabilityText, ct);
        var (twin, similarity) = existing
            .Select(a => (Agent: a, Score: _matcher.Similarity(specVector, a.Embedding)))
            .OrderByDescending(x => x.Score)
            .FirstOrDefault();

        if (twin is not null && similarity >= options.DedupThreshold)
        {
            Extend(twin, spec);
            await registry.UpdateAsync(twin, ct);
            return new FactoryResult(FactoryOutcome.Deduplicated, twin,
                $"Spec '{spec.RoleName}' is {similarity:F2} similar to existing agent '{twin.Name}' (threshold {options.DedupThreshold:F2}); extended that agent instead of creating a new one.",
                spec, similarity);
        }

        var definition = new AgentDefinition
        {
            Name = spec.RoleName,
            Capabilities = spec.Capabilities,
            Tags = spec.Tags,
            Instructions = spec.Instructions,
            ToolSet = spec.Tools,
            Vendor = request.Orchestrator.Vendor,
            ModelName = request.Orchestrator.ModelName,
            IsDynamicallyCreated = true,
            SourceSubtaskId = request.Subtask.Id,
            SessionId = request.SessionId,
            Embedding = specVector
        };

        await registry.RegisterAsync(definition, ct);

        return new FactoryResult(FactoryOutcome.Created, definition,
            $"No agent matched (best {request.PriorMatch?.BestScore ?? 0:F2} < {request.PriorMatch?.Threshold ?? options.MatchThreshold:F2}); synthesized '{definition.Name}' with tools [{string.Join(", ", definition.ToolSet)}]. Closest existing agent '{twin?.Name ?? "-"}' at {similarity:F2} < dedup threshold {options.DedupThreshold:F2}.",
            spec, similarity);
    }

    private FactoryResult Fallback(DynamicAgentRequest request, string reason)
    {
        AgentDefinition? fallback = string.IsNullOrWhiteSpace(request.Orchestrator.FallbackAgent)
            ? null
            : request.Registry.FindByName(request.Orchestrator.FallbackAgent);

        if (fallback is not null)
            return new FactoryResult(FactoryOutcome.LimitReached, fallback, $"{reason} Routing to fallback agent '{fallback.Name}'.");

        // No configured fallback: the nearest existing agent is better than giving up.
        AgentDefinition? nearest = request.PriorMatch?.Ranked.FirstOrDefault()?.Agent;
        return nearest is not null
            ? new FactoryResult(FactoryOutcome.LimitReached, nearest, $"{reason} No fallback agent configured; routing to nearest agent '{nearest.Name}' (score {request.PriorMatch!.BestScore:F2}).")
            : new FactoryResult(FactoryOutcome.Failed, null, $"{reason} No fallback agent configured and the pool is empty.");
    }

    private async Task<AgentSpecification?> RegenerateAsync(
        DynamicAgentRequest request,
        AgentSpecification previous,
        SpecValidation validation,
        IReadOnlyList<AgentDefinition> existing,
        CancellationToken ct)
    {
        string prompt = $"""
            The agent specification below failed verification. Fix ONLY these fields: {string.Join(", ", validation.InvalidFields)}.
            Keep every other field exactly as it is.

            Problems:
            {string.Join("\n", validation.Errors.Select(e => "- " + e))}

            Existing agent names (must not be reused): {string.Join(", ", existing.Select(a => a.Name))}
            Allowed tools:
            {_catalog.Describe()}

            Current specification:
            {JsonSerializer.Serialize(previous)}

            Return the complete corrected JSON object with the same schema.
            """;

        return await _llm.CompleteJsonAsync<AgentSpecification>(request.Target, SystemPrompt, prompt, ct);
    }

    /// <summary>Dedup path: the existing agent absorbs the new requirement instead of a twin being created.</summary>
    internal static void Extend(AgentDefinition agent, AgentSpecification spec)
    {
        if (!agent.Capabilities.Contains(spec.Capabilities, StringComparison.OrdinalIgnoreCase))
            agent.Capabilities = $"{agent.Capabilities}\nAlso: {spec.Capabilities}";

        foreach (var tool in spec.Tools.Where(t => !agent.ToolSet.Contains(t, StringComparer.OrdinalIgnoreCase)))
            agent.ToolSet.Add(tool);

        agent.Instructions = $"{agent.Instructions}\n\nAdditional responsibility: {spec.Instructions}";
        foreach (var tag in spec.Tags.Where(t => !agent.Tags.Contains(t, StringComparer.OrdinalIgnoreCase)))
            agent.Tags.Add(tag);
    }

    private string BuildPrompt(DynamicAgentRequest request, IReadOnlyList<AgentDefinition> existing)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Design ONE new specialist agent for the subtask below.");
        sb.AppendLine();
        sb.AppendLine("SUBTASK:");
        sb.AppendLine($"- description: {request.Subtask.Description}");
        sb.AppendLine($"- required capabilities: {request.Subtask.RequiredCapabilities}");
        sb.AppendLine($"- expected output: {request.Subtask.ExpectedOutput}");
        sb.AppendLine();
        sb.AppendLine("EXISTING AGENTS (none of them matched well enough; do not duplicate them and do not reuse their names):");
        foreach (var a in existing)
            sb.AppendLine($"- {a.Name}: {Truncate(a.Capabilities, 160)}");
        if (request.PriorMatch is { Ranked.Count: > 0 } pm)
            sb.AppendLine($"Closest was '{pm.Ranked[0].Agent.Name}' with similarity {pm.BestScore:F2} (threshold {pm.Threshold:F2}).");
        sb.AppendLine();
        sb.AppendLine("AVAILABLE TOOLS (assign only the minimal subset the agent truly needs; an empty list is fine):");
        sb.AppendLine(_catalog.Describe());
        sb.AppendLine();
        sb.AppendLine("""
            Rules:
            - roleName: PascalCase, ends with "Agent", 3-64 characters, unique.
            - The agent is stored and REUSED for later tasks, so describe the competence, not the current request: no city, date, customer, product or other instance-specific name in roleName, capabilities or instructions. Take such details from the task the agent receives, and never restrict the agent to the particular place or items of the current task.
            - capabilities: 2-4 sentences describing domain competence and what kinds of subtasks it handles. This text is used for matching.
            - instructions: a complete system prompt: role, domain expertise, how to work, output format, and to state clearly when it cannot complete the task. It must also say that when a tool call returns a temporary error (for example 503 or "try again") the agent calls it once more before giving up, and that a tool answer that names an alternative (for example a nearest airport) is followed and mentioned in the result.
            - The instructions must tell the agent to take every fact a tool can supply (names, prices, availability, schedules) from its tools only, never to estimate or invent such values, and to say so when the tools return nothing usable.
            - tools: names from the list above only.
            - tags: 2-5 short lowercase domain keywords.

            JSON schema:
            { "roleName": "...", "capabilities": "...", "instructions": "...", "tools": ["..."], "tags": ["..."] }
            """);
        return sb.ToString();
    }

    private static string Truncate(string s, int max) => s.Length > max ? s[..max] + "..." : s;
}
