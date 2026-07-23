using AgentConductor.Application.Interfaces;
using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using System.Text.Json;

namespace AgentConductor.Infrastructure;

/// <summary>
/// Uses an LLM to decompose a user task into agent profiles and an orchestration strategy.
/// </summary>
public class DecompositionEngine(
    IKernelFactory _kernelFactory,
    IAgentConfigProvider _configProvider,
    ILogger<DecompositionEngine> _logger) : IDecompositionEngine
{
    /// <summary>
    /// JSON schema the LLM is asked to produce.
    /// </summary>
    private sealed class DecompositionSchema
    {
        public string Strategy { get; set; } = "Sequential";
        public string SelectionInstructions { get; set; } = string.Empty;
        public string TerminationInstructions { get; set; } = string.Empty;
        public List<AgentProfileSchema> Agents { get; set; } = [];
    }

    private sealed class AgentProfileSchema
    {
        public string RoleName { get; set; } = string.Empty;
        public string SystemInstructions { get; set; } = string.Empty;
        public List<string> RequiredPlugins { get; set; } = [];
    }

    public async Task<DecompositionResult> DecomposeAsync(
        string task,
        IReadOnlyList<string> availablePlugins,
        CancellationToken ct = default)
    {
        _logger.LogInformation("[DecompositionEngine] Decomposing task: '{Task}'",
            task.Length > 200 ? task[..200] + "..." : task);

        // Resolve a kernel for the decomposition call.
        // We'll reuse the first available agent config's vendor/model as the "planner" LLM.
        var allConfigs = _configProvider.GetAll();
        AgentConfig plannerConfig = allConfigs.Values.FirstOrDefault()
            ?? throw new InvalidOperationException("No agent configurations found. At least one is required for the DecompositionEngine.");

        Kernel kernel = await _kernelFactory.CreateKernelAsync(
            new Application.Requests.KernelCreationRequest(
                plannerConfig.Vendor,
                plannerConfig.ModelName,
                "DecompositionPlanner",
                []));

        string pluginList = availablePlugins.Count > 0
            ? string.Join(", ", availablePlugins)
            : "none";

        string prompt = $$"""
            You are a task decomposition planner for a multi-agent AI system.

            Analyze the following task and determine:
            1. What specialized agents are needed to accomplish this task.
            2. The best orchestration strategy: "Sequential" (agents work in order, each building on the previous output) or "GroupChat" (agents collaborate freely, an AI selects who speaks next).

            Available plugins that agents can use: [{{pluginList}}]

            Rules:
            - Each agent must have a unique RoleName (PascalCase, no spaces, e.g. "ResearcherAgent").
            - SystemInstructions should be clear, detailed persona descriptions telling the agent its role and behavior.
            - RequiredPlugins must only include names from the available plugins list above. Use an empty array if no plugins are needed.
            - Use "Sequential" when the task is a clear pipeline (step A → step B → step C).
            - Use "GroupChat" when agents need to debate, review each other's work, or iterate.
            - If you choose "GroupChat", also provide:
              - SelectionInstructions: instructions for an AI to decide which agent speaks next.
              - TerminationInstructions: instructions with a keyword (e.g. 'TASK_COMPLETE') that signals the conversation should end.
            - Generate between 2 and 6 agents. Do not generate more than necessary.

            Respond with ONLY a valid JSON object matching this schema (no markdown, no explanation):
            {
              "Strategy": "Sequential" | "GroupChat",
              "SelectionInstructions": "...",
              "TerminationInstructions": "...",
              "Agents": [
                {
                  "RoleName": "...",
                  "SystemInstructions": "...",
                  "RequiredPlugins": ["..."]
                }
              ]
            }

            TASK:
            {{task}}
            """;

        IChatCompletionService chatService = kernel.GetRequiredService<IChatCompletionService>();
        ChatHistory history = [new ChatMessageContent(AuthorRole.User, prompt)];

        ChatMessageContent response = await chatService.GetChatMessageContentAsync(history, cancellationToken: ct);
        string rawJson = response.Content?.Trim() ?? "{}";

        _logger.LogDebug("[DecompositionEngine] Raw LLM response: {Response}", rawJson);

        // Strip markdown fences if the LLM wraps the JSON
        rawJson = StripMarkdownFences(rawJson);

        DecompositionSchema schema;
        try
        {
            schema = JsonSerializer.Deserialize<DecompositionSchema>(rawJson, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            }) ?? new DecompositionSchema();
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "[DecompositionEngine] Failed to parse LLM decomposition response. Falling back to single-agent Sequential.");
            schema = new DecompositionSchema
            {
                Strategy = "Sequential",
                Agents =
                [
                    new AgentProfileSchema
                    {
                        RoleName = "GeneralAssistant",
                        SystemInstructions = "You are a helpful assistant. Complete the user's task to the best of your ability.",
                        RequiredPlugins = []
                    }
                ]
            };
        }

        MultiAgentStrategy strategy = Enum.TryParse<MultiAgentStrategy>(schema.Strategy, ignoreCase: true, out var parsed)
            ? parsed
            : MultiAgentStrategy.Sequential;

        var result = new DecompositionResult
        {
            RecommendedStrategy = strategy,
            SelectionInstructions = schema.SelectionInstructions,
            TerminationInstructions = schema.TerminationInstructions,
            Profiles = schema.Agents.Select(a => new DynamicAgentProfile
            {
                RoleName = a.RoleName,
                SystemInstructions = a.SystemInstructions,
                RequiredPlugins = a.RequiredPlugins
                    .Where(p => availablePlugins.Contains(p, StringComparer.OrdinalIgnoreCase))
                    .ToList()
            }).ToList()
        };

        _logger.LogInformation(
            "[DecompositionEngine] Decomposition complete. Strategy={Strategy}, Agents=[{Agents}]",
            result.RecommendedStrategy,
            string.Join(", ", result.Profiles.Select(p => p.RoleName)));

        return result;
    }

    private static string StripMarkdownFences(string text)
    {
        if (text.StartsWith("```"))
        {
            int firstNewline = text.IndexOf('\n');
            if (firstNewline >= 0)
                text = text[(firstNewline + 1)..];

            if (text.EndsWith("```"))
                text = text[..^3];
        }

        return text.Trim();
    }
}
