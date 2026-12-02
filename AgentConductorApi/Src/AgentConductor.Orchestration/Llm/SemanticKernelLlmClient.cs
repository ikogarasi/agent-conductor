using System.Collections.Concurrent;
using System.Text.Json;
using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Requests;
using AgentConductor.Application.Responses;
using AgentConductor.Orchestration.Execution;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AgentConductor.Orchestration.Llm;

public sealed class SemanticKernelLlmClient(
    IKernelFactory _kernelFactory,
    ILogger<SemanticKernelLlmClient> _logger) : IStructuredLlmClient
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    // One plain kernel (no plugins) per vendor/model pair; kernels are cheap but not free.
    private readonly ConcurrentDictionary<LlmTarget, Task<Kernel>> _kernels = new();

    public async Task<T?> CompleteJsonAsync<T>(LlmTarget target, string systemPrompt, string userPrompt, CancellationToken ct) where T : class
    {
        string raw = await CompleteTextAsync(target, systemPrompt, userPrompt, ct);
        string json = ExtractJson(raw);

        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "[LlmClient] Model returned invalid JSON for {Type}. Raw: {Raw}", typeof(T).Name, Truncate(raw));
            return null;
        }
    }

    public async Task<string> CompleteTextAsync(LlmTarget target, string systemPrompt, string userPrompt, CancellationToken ct)
    {
        Kernel kernel = await _kernels.GetOrAdd(target, t => _kernelFactory.CreateKernelAsync(
            new KernelCreationRequest(t.Vendor, t.ModelName, "OrchestratorReasoning", [])));

        IChatCompletionService chat = kernel.GetRequiredService<IChatCompletionService>();
        ChatHistory history = [];
        if (!string.IsNullOrWhiteSpace(systemPrompt))
            history.AddSystemMessage(systemPrompt);
        history.AddUserMessage(userPrompt);

        ChatMessageContent response = await chat.GetChatMessageContentAsync(history, cancellationToken: ct);

        // Planner / factory / aggregation / judge calls are orchestration overhead the comparison must account for.
        var (inputTokens, outputTokens) = AgentInvoker.ExtractTokenUsage([response]);
        LlmCallCounter.Record(1, inputTokens, outputTokens);

        return response.Content?.Trim() ?? string.Empty;
    }

    /// <summary>Strips markdown fences and any prose around the outermost JSON object/array.</summary>
    internal static string ExtractJson(string text)
    {
        text = text.Trim();
        if (text.StartsWith("```"))
        {
            int firstNewline = text.IndexOf('\n');
            if (firstNewline >= 0) text = text[(firstNewline + 1)..];
            if (text.EndsWith("```")) text = text[..^3];
            text = text.Trim();
        }

        int objStart = text.IndexOf('{');
        int arrStart = text.IndexOf('[');
        int start = objStart < 0 ? arrStart : arrStart < 0 ? objStart : Math.Min(objStart, arrStart);
        if (start < 0) return text;

        char close = text[start] == '{' ? '}' : ']';
        int end = text.LastIndexOf(close);
        return end > start ? text[start..(end + 1)] : text;
    }

    private static string Truncate(string s) => s.Length > 300 ? s[..300] + "..." : s;
}
