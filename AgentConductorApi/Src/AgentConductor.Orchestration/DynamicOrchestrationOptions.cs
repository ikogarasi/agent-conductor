namespace AgentConductor.Orchestration;

/// <summary>Tunables of the Dynamic strategy; bound from the <c>DynamicOrchestration</c> configuration section.</summary>
public sealed class DynamicOrchestrationOptions
{
    public const string SectionName = "DynamicOrchestration";

    /// <summary>Minimum cosine similarity for an existing agent to be considered competent for a subtask.</summary>
    public double MatchThreshold { get; set; } = 0.75;

    /// <summary>Similarity at or above which a synthesized agent spec is treated as a duplicate of an existing agent.</summary>
    public double DedupThreshold { get; set; } = 0.90;

    public int MaxDynamicAgentsPerTask { get; set; } = 3;

    /// <summary>Re-executions of the same subtask (with failure context) before re-planning is triggered.</summary>
    public int MaxRetriesPerSubtask { get; set; } = 1;

    public int MaxReplansPerTask { get; set; } = 2;

    public int MaxParallelism { get; set; } = 4;

    public int MaxSubtasks { get; set; } = 8;

    public VerificationOptions Verification { get; set; } = new();

    public sealed class VerificationOptions
    {
        /// <summary>
        /// Adds a generic LLM-as-judge pass after the deterministic checks, for subtasks that carry no criteria
        /// of their own.
        /// </summary>
        public bool UseLlmJudge { get; set; }

        /// <summary>
        /// Judges every subtask against the pass/fail criteria the planner wrote for it (one judge call per node
        /// that has criteria). Turn off to run the deterministic checks only and save LLM calls.
        /// </summary>
        public bool UseGeneratedCriteria { get; set; } = true;
    }
}
