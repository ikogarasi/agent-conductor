using AgentConductor.Domain.Entities;

namespace AgentConductor.Application.Interfaces;

/// <summary>
/// Analyzes a user task and determines what agents and orchestration strategy are needed.
/// </summary>
public interface IDecompositionEngine
{
    /// <summary>
    /// Decomposes the given task text into a set of agent profiles and a recommended strategy.
    /// </summary>
    /// <param name="task">The user's task or request text.</param>
    /// <param name="availablePlugins">Names of plugins available in the registry for the LLM to assign.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A <see cref="DecompositionResult"/> with the recommended agents and strategy.</returns>
    Task<DecompositionResult> DecomposeAsync(string task, IReadOnlyList<string> availablePlugins, CancellationToken ct = default);
}
