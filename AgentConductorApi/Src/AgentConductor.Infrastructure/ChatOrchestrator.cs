using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Requests;
using AgentConductor.Application.Responses;
using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.Agents.Orchestration.GroupChat;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AgentConductor.Infrastructure;

public class ChatOrchestrator(
    IAgentConfigProvider _configProvider,
    IAgentFactory _agentFactory,
    IOrchestrationStrategyProvider _strategyProvider,
    ILogger<ChatOrchestrator> _logger) : IChatOrchestrator
{
    private static readonly TimeSpan OrchestrationTimeout = TimeSpan.FromMinutes(5);

    public async Task<ChatMessageContent[]> OrchestrateAsync(
        AgentCreationRequest request,
        ChatHistory history,
        CancellationToken ct,
        OrchestrationTraceBuilder? trace = null)
    {
        AgentConfig config = _configProvider.GetByName(request.Name);

        _logger.LogInformation("Orchestrating agent '{AgentName}' with type '{AgentType}' and strategy '{Strategy}'.",
            config.Name, config.Type, config.MultiAgentStrategy);

        trace?.AddStep("orchestration_start", config.Name,
            $"Type={config.Type}, Strategy={config.MultiAgentStrategy}");

        return config.Type switch
        {
            AgentType.SingleAgent => await InvokeSingleAgentAsync(request, history, ct, trace),
            AgentType.MultiAgent => await InvokeMultiAgentAsync(config, history, ct, trace),
            _ => throw new InvalidOperationException($"Unknown agent type: {config.Type}")
        };
    }

    private async Task<ChatMessageContent[]> InvokeSingleAgentAsync(
        AgentCreationRequest request,
        ChatHistory history,
        CancellationToken ct,
        OrchestrationTraceBuilder? trace)
    {
        trace?.BeginStep();
        ChatCompletionAgent agent = await _agentFactory.CreateAgent(request);
        trace?.AddStep("agent_created", request.Name,
            $"Vendor={request.Vendor}, Model={request.ModelName}");

        trace?.BeginStep();
        var responses = await InvokeWithRetryAsync(agent, history, ct);

        var (inputTokens, outputTokens) = ExtractTokenUsage(responses);
        string preview = responses.FirstOrDefault()?.Content ?? "";
        if (preview.Length > 200) preview = preview[..200] + "...";
        trace?.AddStep("agent_responded", request.Name,
            $"{responses.Count} message(s), tokens: {inputTokens}in/{outputTokens}out. Preview: {preview}",
            inputTokens, outputTokens);

        _logger.LogInformation("Single agent '{AgentName}' produced {Count} response(s), tokens: {Input}in/{Output}out.",
            request.Name, responses.Count, inputTokens, outputTokens);
        return [.. responses];
    }

    private async Task<ChatMessageContent[]> InvokeMultiAgentAsync(
        AgentConfig config,
        ChatHistory history,
        CancellationToken ct,
        OrchestrationTraceBuilder? trace)
    {
        if (config.Agents is not { Length: > 0 })
            throw new InvalidOperationException(
                $"Multi-agent '{config.Name}' has no child agents configured.");

        var agents = new List<ChatCompletionAgent>();
        foreach (string childName in config.Agents)
        {
            AgentConfig childConfig = _configProvider.GetByName(childName);
            AgentCreationRequest childRequest = new(
                childConfig.Name,
                childConfig.Vendor,
                childConfig.ModelName,
                childConfig.Instructions,
                childConfig.Plugins.Cast<Domain.Interfaces.IPluginConfig>().ToList());

            trace?.BeginStep();
            agents.Add(await _agentFactory.CreateAgent(childRequest));
            trace?.AddStep("agent_created", childConfig.Name,
                $"Vendor={childConfig.Vendor}, Model={childConfig.ModelName}, Plugins=[{string.Join(", ", childConfig.Plugins.Select(p => p.Name))}]");
        }

        string task = history.LastOrDefault(m => m.Role == AuthorRole.User)?.Content
            ?? string.Empty;

        return config.MultiAgentStrategy switch
        {
            MultiAgentStrategy.Sequential => await InvokeSequentialAsync(agents, task, ct, trace),
            MultiAgentStrategy.GroupChat => await InvokeGroupChatAsync(config, agents, task, ct, trace),
            _ => throw new InvalidOperationException(
                $"Unknown orchestration strategy: {config.MultiAgentStrategy}")
        };
    }

    private async Task<ChatMessageContent[]> InvokeSequentialAsync(
        List<ChatCompletionAgent> agents,
        string task,
        CancellationToken ct,
        OrchestrationTraceBuilder? trace)
    {
        var responses = new List<ChatMessageContent>();
        ChatHistory pipelineHistory = [];
        pipelineHistory.AddUserMessage(task);

        _logger.LogInformation("Starting sequential pipeline with {Count} agents.", agents.Count);
        trace?.AddStep("pipeline_start", "",
            $"Sequential pipeline with {agents.Count} agents: [{string.Join(" → ", agents.Select(a => a.Name))}]");

        foreach (ChatCompletionAgent agent in agents)
        {
            _logger.LogInformation("[Sequential] Invoking agent '{AgentName}' with history ({Count} messages).",
                agent.Name, pipelineHistory.Count);
            trace?.BeginStep();

            var agentResponses = await InvokeWithRetryAsync(agent, pipelineHistory, ct);

            string agentOutput = string.Join("\n", agentResponses
                .Where(r => !string.IsNullOrWhiteSpace(r.Content))
                .Select(r => r.Content));

            var (inputTokens, outputTokens) = ExtractTokenUsage(agentResponses);

            _logger.LogInformation("[Sequential] Agent '{AgentName}' responded ({Length} chars), tokens: {Input}in/{Output}out.",
                agent.Name, agentOutput.Length, inputTokens, outputTokens);

            string preview = agentOutput.Length > 200 ? agentOutput[..200] + "..." : agentOutput;
            trace?.AddStep("agent_responded", agent.Name!,
                $"History: {pipelineHistory.Count} msgs → Output: {agentOutput.Length} chars, tokens: {inputTokens}in/{outputTokens}out. Preview: {preview}",
                inputTokens, outputTokens);

            responses.AddRange(agentResponses);
            pipelineHistory.Add(new ChatMessageContent(AuthorRole.User, $"[{agent.Name}]: {agentOutput}") { AuthorName = agent.Name });
        }

        _logger.LogInformation("Sequential pipeline completed with {Count} response(s).", responses.Count);
        trace?.AddStep("pipeline_complete", "", $"Sequential pipeline finished with {responses.Count} total response(s)");
        return [.. responses];
    }

    private async Task<ChatMessageContent[]> InvokeGroupChatAsync(
        AgentConfig config,
        List<ChatCompletionAgent> agents,
        string task,
        CancellationToken ct,
        OrchestrationTraceBuilder? trace)
    {
        Kernel strategyKernel = agents[0].Kernel;
        GroupChatManager manager = _strategyProvider.Resolve(config, strategyKernel);

        var agentMap = agents.ToDictionary(a => a.Name!, StringComparer.OrdinalIgnoreCase);
        var responses = new List<ChatMessageContent>();
        ChatHistory sharedHistory = [];
        sharedHistory.AddUserMessage(task);

        int maxTurns = 15;
        int consecutiveSameAgent = 0;
        string? lastSelectedAgent = null;
        _logger.LogInformation("Starting manual group chat with {Count} agents, max {Max} turns.", agents.Count, maxTurns);
        trace?.AddStep("groupchat_start", "",
            $"Group chat with {agents.Count} agents, max {maxTurns} turns. Agents: [{string.Join(", ", agents.Select(a => a.Name))}]");

        for (int turn = 0; turn < maxTurns; turn++)
        {
            trace?.BeginStep();
            var selectionResult = await manager.SelectNextAgent(sharedHistory, default!, ct);
            string nextAgentName = selectionResult.Value;

            _logger.LogInformation("[GroupChat] Turn {Turn}: Manager selected '{AgentName}'. Reason: {Reason}",
                turn + 1, nextAgentName, selectionResult.Reason);
            trace?.AddStep("agent_selected", nextAgentName,
                $"Turn {turn + 1}: {selectionResult.Reason}");

            if (!agentMap.TryGetValue(nextAgentName, out ChatCompletionAgent? agent))
            {
                _logger.LogWarning("[GroupChat] Selected agent '{AgentName}' not found, defaulting to first agent.", nextAgentName);
                trace?.AddStep("selection_fallback", agents[0].Name!,
                    $"Agent '{nextAgentName}' not found, falling back to '{agents[0].Name}'");
                agent = agents[0];
            }

            if (string.Equals(nextAgentName, lastSelectedAgent, StringComparison.OrdinalIgnoreCase))
                consecutiveSameAgent++;
            else
                consecutiveSameAgent = 1;
            lastSelectedAgent = nextAgentName;

            if (consecutiveSameAgent >= 3)
            {
                _logger.LogWarning("[GroupChat] Agent '{AgentName}' selected {Count} times consecutively. Breaking potential loop.", nextAgentName, consecutiveSameAgent);
                trace?.AddStep("loop_detected", nextAgentName, $"Same agent selected {consecutiveSameAgent} times in a row. Terminating.");
                break;
            }

            trace?.BeginStep();
            var agentResponses = await InvokeWithRetryAsync(agent, sharedHistory, ct);
            var (inputTokens, outputTokens) = ExtractTokenUsage(agentResponses);

            foreach (var msg in agentResponses)
            {
                if (!string.IsNullOrWhiteSpace(msg.Content))
                {
                    sharedHistory.Add(new ChatMessageContent(AuthorRole.User, $"[{agent.Name}]: {msg.Content}") { AuthorName = agent.Name });
                    responses.Add(msg);
                    _logger.LogInformation("[GroupChat] Agent '{AgentName}' responded ({Length} chars), tokens: {Input}in/{Output}out.",
                        agent.Name, msg.Content.Length, inputTokens, outputTokens);

                    string preview = msg.Content.Length > 200 ? msg.Content[..200] + "..." : msg.Content;
                    trace?.AddStep("agent_responded", agent.Name!,
                        $"Turn {turn + 1}: {msg.Content.Length} chars, tokens: {inputTokens}in/{outputTokens}out. Preview: {preview}",
                        inputTokens, outputTokens);
                }
            }

            trace?.BeginStep();
            var terminationResult = await manager.ShouldTerminate(sharedHistory, ct);
            trace?.AddStep("termination_check", "",
                $"Turn {turn + 1}: {(terminationResult.Value ? "TERMINATE" : "CONTINUE")}. Reason: {terminationResult.Reason}");

            if (terminationResult.Value)
            {
                _logger.LogInformation("[GroupChat] Terminating after {Turns} turn(s). Reason: {Reason}",
                    turn + 1, terminationResult.Reason);
                break;
            }
        }

        _logger.LogInformation("Group chat completed with {Count} response(s).", responses.Count);
        trace?.AddStep("groupchat_complete", "", $"Group chat finished with {responses.Count} total response(s)");
        return [.. responses];
    }

    private static (int InputTokens, int OutputTokens) ExtractTokenUsage(List<ChatMessageContent> responses)
    {
        int input = 0, output = 0;

        foreach (var response in responses)
        {
            if (response.Metadata?.TryGetValue("Usage", out var usageObj) == true && usageObj is not null)
            {
                var usageType = usageObj.GetType();

                var inputProp = usageType.GetProperty("InputTokenCount");
                var outputProp = usageType.GetProperty("OutputTokenCount");

                if (inputProp?.GetValue(usageObj) is int inp) input += inp;
                if (outputProp?.GetValue(usageObj) is int outp) output += outp;
            }
        }

        return (input, output);
    }

    private async Task<List<ChatMessageContent>> InvokeWithRetryAsync(
        ChatCompletionAgent agent,
        ChatHistory history,
        CancellationToken ct,
        int maxRetries = 3)
    {
        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                var responses = new List<ChatMessageContent>();
                await foreach (ChatMessageContent message in agent.InvokeAsync(history, cancellationToken: ct))
                {
                    responses.Add(message);
                }
                return responses;
            }
            catch (HttpOperationException ex) when (
                attempt < maxRetries &&
                ex.Message.Contains("503") || ex.Message.Contains("429") || ex.Message.Contains("Service Unavailable"))
            {
                int delay = attempt * 5;
                _logger.LogWarning("Agent '{AgentName}' got transient error (attempt {Attempt}/{Max}). Retrying in {Delay}s...",
                    agent.Name, attempt, maxRetries, delay);
                await Task.Delay(TimeSpan.FromSeconds(delay), ct);
            }
        }

        throw new InvalidOperationException($"Agent '{agent.Name}' failed after {maxRetries} retries.");
    }
}
