using AgentConductor.Domain.Enums;

namespace AgentConductor.Domain.Entities;

/// <summary>
/// The full output of the Decomposition Engine: the agents to create and the strategy to use.
/// </summary>
public class DecompositionResult
{
    /// <summary>
    /// The orchestration strategy recommended by the LLM for this task.
    /// </summary>
    public MultiAgentStrategy RecommendedStrategy { get; set; } = MultiAgentStrategy.Sequential;

    /// <summary>
    /// The dynamically generated agent profiles.
    /// </summary>
    public List<DynamicAgentProfile> Profiles { get; set; } = [];

    /// <summary>
    /// LLM-generated selection instructions for GroupChat strategy (who speaks next).
    /// Only populated when RecommendedStrategy is GroupChat.
    /// </summary>
    public string SelectionInstructions { get; set; } = string.Empty;

    /// <summary>
    /// LLM-generated termination instructions for GroupChat strategy.
    /// Only populated when RecommendedStrategy is GroupChat.
    /// </summary>
    public string TerminationInstructions { get; set; } = string.Empty;
}
