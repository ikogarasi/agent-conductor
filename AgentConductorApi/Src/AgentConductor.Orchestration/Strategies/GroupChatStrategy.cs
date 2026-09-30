using AgentConductor.Application.Interfaces;
using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;
using AgentConductor.Orchestration.Execution;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.Agents.Orchestration.GroupChat;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AgentConductor.Orchestration.Strategies;

/// <summary>
/// Selector-loop: an LLM manager picks the next speaker each turn until a termination keyword appears
/// or a loop/turn limit is hit.
/// </summary>
public sealed class GroupChatStrategy(
    IChildAgentBuilder _agentBuilder,
    IAgentInvoker _invoker,
    IOrchestrationStrategyProvider _managerProvider,
    ILogger<GroupChatStrategy> _logger) : IOrchestrationStrategy
{
    private const int MaxTurns = 15;
    private const int MaxConsecutiveSameAgent = 3;

    public string Name => "GroupChat";

    public bool CanHandle(AgentConfig config) =>
        config.Type == AgentType.MultiAgent && config.MultiAgentStrategy == MultiAgentStrategy.GroupChat;

    public async Task<OrchestrationResult> ExecuteAsync(OrchestrationContext context, CancellationToken ct)
    {
        List<ChatCompletionAgent> agents = await _agentBuilder.BuildChildrenAsync(context.Config, context.Trace);
        var trace = context.Trace;
        string task = context.TaskText;

        Kernel strategyKernel = agents[0].Kernel;
        GroupChatManager manager = _managerProvider.Resolve(context.Config, strategyKernel);

        var agentMap = agents.ToDictionary(a => a.Name!, StringComparer.OrdinalIgnoreCase);
        var responses = new List<ChatMessageContent>();
        ChatHistory sharedHistory = [];
        sharedHistory.AddUserMessage(task);

        int consecutiveSameAgent = 0;
        string? lastSelectedAgent = null;
        _logger.LogInformation("Starting group chat with {Count} agents, max {Max} turns.", agents.Count, MaxTurns);
        trace?.AddStep("groupchat_start", "",
            $"Group chat with {agents.Count} agents, max {MaxTurns} turns. Agents: [{string.Join(", ", agents.Select(a => a.Name))}]");

        for (int turn = 0; turn < MaxTurns; turn++)
        {
            trace?.BeginStep();
            var selectionResult = await manager.SelectNextAgent(sharedHistory, default!, ct);
            string nextAgentName = selectionResult.Value;

            _logger.LogInformation("[GroupChat] Turn {Turn}: Manager selected '{AgentName}'. Reason: {Reason}",
                turn + 1, nextAgentName, selectionResult.Reason);
            trace?.AddStep("agent_selected", nextAgentName, $"Turn {turn + 1}: {selectionResult.Reason}");

            if (!agentMap.TryGetValue(nextAgentName, out ChatCompletionAgent? agent))
            {
                _logger.LogWarning("[GroupChat] Selected agent '{AgentName}' not found, defaulting to first agent.", nextAgentName);
                trace?.AddStep("selection_fallback", agents[0].Name!,
                    $"Agent '{nextAgentName}' not found, falling back to '{agents[0].Name}'");
                agent = agents[0];
            }

            consecutiveSameAgent = string.Equals(nextAgentName, lastSelectedAgent, StringComparison.OrdinalIgnoreCase)
                ? consecutiveSameAgent + 1
                : 1;
            lastSelectedAgent = nextAgentName;

            if (consecutiveSameAgent >= MaxConsecutiveSameAgent)
            {
                _logger.LogWarning("[GroupChat] Agent '{AgentName}' selected {Count} times consecutively. Breaking potential loop.",
                    nextAgentName, consecutiveSameAgent);
                trace?.AddStep("loop_detected", nextAgentName, $"Same agent selected {consecutiveSameAgent} times in a row. Terminating.");
                break;
            }

            trace?.BeginStep();
            AgentInvocationResult result = await _invoker.InvokeAsync(agent, sharedHistory, ct);

            foreach (var msg in result.Messages.Where(m => !string.IsNullOrWhiteSpace(m.Content)))
            {
                sharedHistory.Add(new ChatMessageContent(AuthorRole.User, $"[{agent.Name}]: {msg.Content}") { AuthorName = agent.Name });
                responses.Add(msg);
                _logger.LogInformation("[GroupChat] Agent '{AgentName}' responded ({Length} chars), tokens: {Input}in/{Output}out.",
                    agent.Name, msg.Content!.Length, result.InputTokens, result.OutputTokens);

                trace?.AddStep("agent_responded", agent.Name!,
                    $"Turn {turn + 1}: {msg.Content.Length} chars, tokens: {result.InputTokens}in/{result.OutputTokens}out. Preview: {SingleAgentStrategy.Preview(msg.Content)}",
                    result.InputTokens, result.OutputTokens);
            }

            trace?.BeginStep();
            var terminationResult = await manager.ShouldTerminate(sharedHistory, ct);
            trace?.AddStep("termination_check", "",
                $"Turn {turn + 1}: {(terminationResult.Value ? "TERMINATE" : "CONTINUE")}. Reason: {terminationResult.Reason}");

            if (terminationResult.Value)
            {
                _logger.LogInformation("[GroupChat] Terminating after {Turns} turn(s). Reason: {Reason}", turn + 1, terminationResult.Reason);
                break;
            }
        }

        _logger.LogInformation("Group chat completed with {Count} response(s).", responses.Count);
        trace?.AddStep("groupchat_complete", "", $"Group chat finished with {responses.Count} total response(s)");
        return new OrchestrationResult([.. responses]);
    }
}
