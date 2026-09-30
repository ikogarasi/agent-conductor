using AgentConductor.Domain.Entities;

namespace AgentConductor.Orchestration.Matching;

public sealed record AgentMatch(AgentDefinition Agent, double Score);

/// <summary>
/// Outcome of matching a subtask against the pool. <see cref="Best"/> is null when nothing clears the threshold:
/// that explicit "not found" verdict is what triggers the Dynamic Agent Factory.
/// </summary>
public sealed record MatchResult(
    AgentDefinition? Best,
    double BestScore,
    double Threshold,
    IReadOnlyList<AgentMatch> Ranked)
{
    public bool Found => Best is not null;
}

/// <summary>Agent Capability Matcher: picks the most competent existing agent for a subtask, or none.</summary>
public interface IAgentCapabilityMatcher
{
    Task<MatchResult> MatchAsync(Subtask subtask, IReadOnlyList<AgentDefinition> candidates, CancellationToken ct);

    /// <summary>Cosine similarity in [-1, 1]; 0 when the vectors are not comparable.</summary>
    double Similarity(ReadOnlySpan<float> a, ReadOnlySpan<float> b);
}
