using AgentConductor.Application.Responses;
using AgentConductor.Domain.Entities;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AgentConductor.Orchestration.Strategies;

/// <summary>
/// Everything a strategy needs to run one orchestration request.
/// </summary>
public sealed record OrchestrationContext(
    AgentConfig Config,
    ChatHistory History,
    string SessionId,
    OrchestrationTraceBuilder? Trace)
{
    /// <summary>The latest user message; this is the task the orchestrator must solve.</summary>
    public string TaskText =>
        History.LastOrDefault(m => m.Role == AuthorRole.User)?.Content ?? string.Empty;
}

/// <summary>
/// Output of a strategy run. <see cref="TaskId"/> is populated only by strategies that persist a task aggregate.
/// </summary>
public sealed record OrchestrationResult(
    ChatMessageContent[] Messages,
    Guid? TaskId = null);
