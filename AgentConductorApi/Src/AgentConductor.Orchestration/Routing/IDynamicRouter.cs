using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration.Factory;
using AgentConductor.Orchestration.Llm;
using AgentConductor.Orchestration.Logging;
using AgentConductor.Orchestration.Matching;
using AgentConductor.Orchestration.Registry;

namespace AgentConductor.Orchestration.Routing;

public sealed record RoutingRequest(
    LlmTarget Target,
    AgentConfig Orchestrator,
    Subtask Subtask,
    string SessionId,
    IAgentRegistry Registry,
    IDecisionLog Log);

public sealed record RoutingDecision(
    AgentDefinition Agent,
    string Rationale,
    MatchResult Match,
    FactoryResult? Factory);

/// <summary>
/// Dynamic Router: chooses the executor of a ready subtask. Existing competent agent first; otherwise the
/// Dynamic Agent Factory. Returns null only when no agent at all can be provided.
/// </summary>
public interface IDynamicRouter
{
    Task<RoutingDecision?> RouteAsync(RoutingRequest request, CancellationToken ct);
}
