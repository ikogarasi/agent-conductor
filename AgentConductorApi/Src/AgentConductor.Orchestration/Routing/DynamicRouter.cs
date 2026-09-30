using System.Diagnostics;
using AgentConductor.Domain.Enums;
using AgentConductor.Orchestration.Factory;
using AgentConductor.Orchestration.Matching;

namespace AgentConductor.Orchestration.Routing;

public sealed class DynamicRouter(
    IAgentCapabilityMatcher _matcher,
    IDynamicAgentFactory _factory) : IDynamicRouter
{
    public async Task<RoutingDecision?> RouteAsync(RoutingRequest request, CancellationToken ct)
    {
        var subtask = request.Subtask;
        var sw = Stopwatch.StartNew();

        MatchResult match = await _matcher.MatchAsync(subtask, request.Registry.Agents, ct);
        var ranking = match.Ranked.Take(3).Select(r => new { r.Agent.Name, Score = Math.Round(r.Score, 3) }).ToList();

        if (match.Found)
        {
            string rationale = $"Subtask '{subtask.Key}' matched agent '{match.Best!.Name}' with similarity {match.BestScore:F2} (threshold {match.Threshold:F2}).";
            await request.Log.LogAsync(OrchestratorDecisionType.CapabilityMatch, rationale, subtask.Id, match.Best.Name,
                new { subtask.Key, Threshold = match.Threshold, Ranking = ranking }, sw.Elapsed.TotalMilliseconds, ct: ct);
            await request.Log.LogAsync(OrchestratorDecisionType.Routing,
                $"Subtask '{subtask.Key}' routed to existing agent '{match.Best.Name}'.", subtask.Id, match.Best.Name, ct: ct);
            return new RoutingDecision(match.Best, rationale, match, null);
        }

        await request.Log.LogAsync(OrchestratorDecisionType.CapabilityMatch,
            $"No agent competent for subtask '{subtask.Key}': best similarity {match.BestScore:F2} < threshold {match.Threshold:F2}. Requesting a new agent from the factory.",
            subtask.Id, payload: new { subtask.Key, Threshold = match.Threshold, Ranking = ranking }, elapsedMs: sw.Elapsed.TotalMilliseconds, ct: ct);

        sw.Restart();
        FactoryResult factory = await _factory.TryCreateAsync(
            new DynamicAgentRequest(request.Target, request.Orchestrator, subtask, request.SessionId, request.Registry, match), ct);

        var decisionType = factory.Outcome switch
        {
            FactoryOutcome.Created => OrchestratorDecisionType.AgentCreated,
            FactoryOutcome.Deduplicated => OrchestratorDecisionType.AgentDeduplicated,
            _ => OrchestratorDecisionType.FallbackAgent
        };

        await request.Log.LogAsync(decisionType, factory.Rationale, subtask.Id, factory.Agent?.Name ?? string.Empty,
            new { factory.Outcome, factory.Similarity, Spec = factory.Spec }, sw.Elapsed.TotalMilliseconds, ct: ct);

        if (factory.Agent is null)
            return null;

        await request.Log.LogAsync(OrchestratorDecisionType.Routing,
            $"Subtask '{subtask.Key}' routed to {(factory.Outcome == FactoryOutcome.Created ? "newly created" : factory.Outcome == FactoryOutcome.Deduplicated ? "extended" : "fallback")} agent '{factory.Agent.Name}'.",
            subtask.Id, factory.Agent.Name, ct: ct);

        return new RoutingDecision(factory.Agent, factory.Rationale, match, factory);
    }
}
