using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Responses;
using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Agents.Orchestration.GroupChat;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AgentConductor.Orchestration.Strategies;

/// <summary>Resolves the SK <see cref="GroupChatManager"/> used by the GroupChat strategy.</summary>
public class OrchestrationStrategyProvider(ILogger<OrchestrationStrategyProvider> _logger) : IOrchestrationStrategyProvider
{
    public GroupChatManager Resolve(AgentConfig config, Kernel kernel)
    {
        _logger.LogInformation("Resolving GroupChatManager for strategy '{Strategy}' on orchestrator '{Name}'.",
            config.MultiAgentStrategy, config.Name);

        return config.MultiAgentStrategy switch
        {
            MultiAgentStrategy.GroupChat => new AiGroupChatManager(
                kernel,
                config.SelectionInstructions,
                config.TerminalInstructions,
                config.Agents,
                _logger)
            {
                MaximumInvocationCount = 25
            },
            _ => throw new InvalidOperationException(
                $"Strategy '{config.MultiAgentStrategy}' does not use GroupChatManager. Only GroupChat strategy is supported here.")
        };
    }
}

/// <summary>
/// A GroupChatManager that uses the LLM to select the next agent and decide when to terminate,
/// driven by SelectionInstructions and TerminalInstructions from the agent config.
/// </summary>
internal sealed class AiGroupChatManager : GroupChatManager
{
    private readonly Kernel _kernel;
    private readonly string _selectionInstructions;
    private readonly string _terminationInstructions;
    private readonly IReadOnlyList<string> _agentNames;
    private readonly ILogger _logger;

    public AiGroupChatManager(
        Kernel kernel,
        string selectionInstructions,
        string terminationInstructions,
        IReadOnlyList<string> agentNames,
        ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(selectionInstructions))
            throw new ArgumentException("SelectionInstructions are required for GroupChat strategy.", nameof(selectionInstructions));
        if (string.IsNullOrWhiteSpace(terminationInstructions))
            throw new ArgumentException("TerminalInstructions are required for GroupChat strategy.", nameof(terminationInstructions));

        _kernel = kernel;
        _selectionInstructions = selectionInstructions;
        _terminationInstructions = terminationInstructions;
        _agentNames = agentNames;
        _logger = logger;
    }

    public override async ValueTask<GroupChatManagerResult<string>> SelectNextAgent(
        ChatHistory history,
        GroupChatTeam team,
        CancellationToken cancellationToken = default)
    {
        string agentList = string.Join(", ", _agentNames);

        string prompt = $"""
                         {_selectionInstructions}

                         Available agents: {agentList}

                         Based on the conversation so far, respond with ONLY the name of the agent that should act next.
                         """;

        ChatHistory selectionHistory = [.. history, new ChatMessageContent(AuthorRole.User, prompt)];

        IChatCompletionService chatService = _kernel.GetRequiredService<IChatCompletionService>();
        ChatMessageContent result = await chatService.GetChatMessageContentAsync(
            selectionHistory, cancellationToken: cancellationToken);
        LlmCallCounter.Record();

        string response = result.Content?.Trim() ?? _agentNames[0];

        // Match against known agent names
        string selectedAgent = _agentNames.FirstOrDefault(name =>
            response.Contains(name, StringComparison.OrdinalIgnoreCase)) ?? _agentNames[0];

        _logger.LogInformation("[GroupChat] Selected next agent: '{AgentName}' (raw LLM response: '{Response}').",
            selectedAgent, response);

        return new GroupChatManagerResult<string>(selectedAgent)
        {
            Reason = $"AI selected agent: {selectedAgent}"
        };
    }

    public override async ValueTask<GroupChatManagerResult<bool>> ShouldTerminate(
        ChatHistory history,
        CancellationToken cancellationToken = default)
    {
        GroupChatManagerResult<bool> baseResult = await base.ShouldTerminate(history, cancellationToken);
        if (baseResult.Value)
            return baseResult;

        // Keyword-based termination: check recent messages for termination keywords
        foreach (var msg in history.TakeLast(5))
        {
            string? content = msg.Content;
            if (string.IsNullOrWhiteSpace(content))
                continue;

            _logger.LogDebug("[GroupChat] Checking message (Role={Role}, Author={Author}): '{Content}'",
                msg.Role, msg.AuthorName ?? "unknown", content.Length > 100 ? content[..100] : content);

            if (ContainsTerminationKeyword(content))
            {
                _logger.LogInformation("[GroupChat] Termination keyword detected in message from '{Author}'. Terminating.",
                    msg.AuthorName ?? "unknown");
                return new GroupChatManagerResult<bool>(true)
                {
                    Reason = "Termination keyword detected in conversation."
                };
            }
        }

        _logger.LogDebug("[GroupChat] No termination keyword detected in last {Count} messages. Continuing.", history.Count);
        return new GroupChatManagerResult<bool>(false)
        {
            Reason = "No termination keyword detected yet."
        };
    }

    /// <summary>
    /// Checks if the text contains any termination keyword extracted from the termination instructions.
    /// Looks for patterns like 'outputs X' or common signals.
    /// </summary>
    private bool ContainsTerminationKeyword(string text)
    {
        // Extract quoted keywords from termination instructions using both single quotes and apostrophes
        foreach (System.Text.RegularExpressions.Match match in
            System.Text.RegularExpressions.Regex.Matches(_terminationInstructions, @"[''\u2018\u2019]([^''\u2018\u2019]+)[''\u2018\u2019]"))
        {
            string keyword = match.Groups[1].Value;
            if (text.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogDebug("[GroupChat] Found termination keyword '{Keyword}' in text.", keyword);
                return true;
            }
        }

        // Also check for ALLCAPS words from the instructions that look like signal keywords (e.g., ITINERARY_COMPLETE)
        foreach (System.Text.RegularExpressions.Match match in
            System.Text.RegularExpressions.Regex.Matches(_terminationInstructions, @"\b([A-Z][A-Z_]{2,})\b"))
        {
            string keyword = match.Groups[1].Value;
            if (text.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogDebug("[GroupChat] Found termination keyword '{Keyword}' in text.", keyword);
                return true;
            }
        }

        return false;
    }

    public override ValueTask<GroupChatManagerResult<string>> FilterResults(
        ChatHistory history,
        CancellationToken cancellationToken = default)
    {
        string lastMessage = history.LastOrDefault()?.Content ?? string.Empty;
        return ValueTask.FromResult(new GroupChatManagerResult<string>(lastMessage)
        {
            Reason = "Returning last message as final result."
        });
    }

    public override ValueTask<GroupChatManagerResult<bool>> ShouldRequestUserInput(
        ChatHistory history,
        CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult(new GroupChatManagerResult<bool>(false)
        {
            Reason = "No user input requested."
        });
    }
}
