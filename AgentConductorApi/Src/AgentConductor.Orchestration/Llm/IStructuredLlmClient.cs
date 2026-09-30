namespace AgentConductor.Orchestration.Llm;

/// <summary>Which model answers a planner/factory/verifier call. Taken from the Dynamic orchestrator's YAML config.</summary>
public readonly record struct LlmTarget(string Vendor, string ModelName);

/// <summary>
/// Thin LLM facade for the orchestrator's own reasoning calls (planning, agent synthesis, verification, aggregation).
/// Keeps prompt/JSON plumbing out of the decision-making components and makes them testable with a fake.
/// </summary>
public interface IStructuredLlmClient
{
    /// <summary>Asks for a JSON object and deserializes it; returns null when the model output is not valid JSON.</summary>
    Task<T?> CompleteJsonAsync<T>(LlmTarget target, string systemPrompt, string userPrompt, CancellationToken ct) where T : class;

    Task<string> CompleteTextAsync(LlmTarget target, string systemPrompt, string userPrompt, CancellationToken ct);
}
