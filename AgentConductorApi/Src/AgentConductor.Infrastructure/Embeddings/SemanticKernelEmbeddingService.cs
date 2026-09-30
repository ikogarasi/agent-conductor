using System.ClientModel;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using AgentConductor.Application.Interfaces;
using Azure.AI.OpenAI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using OpenAI;

namespace AgentConductor.Infrastructure.Embeddings;

/// <summary>
/// Embeddings through the OpenAI-compatible SDKs already pulled in by Semantic Kernel. Configured by the
/// <c>Embeddings</c> section (Vendor, ModelName); credentials come from the matching <c>AiVendors</c> entry.
/// </summary>
public sealed class SemanticKernelEmbeddingService : IEmbeddingService
{
    public const string SectionName = "Embeddings";

    private readonly IEmbeddingGenerator<string, Embedding<float>> _generator;
    private readonly ConcurrentDictionary<string, float[]> _cache = new();
    private readonly ILogger<SemanticKernelEmbeddingService> _logger;

    public SemanticKernelEmbeddingService(IConfiguration configuration, ILogger<SemanticKernelEmbeddingService> logger)
    {
        _logger = logger;
        string vendor = configuration[$"{SectionName}:Vendor"] ?? "OpenAI";
        string model = configuration[$"{SectionName}:ModelName"] ?? "text-embedding-3-small";
        string section = $"AiVendors:{vendor}";

        _generator = vendor switch
        {
            "AzureOpenAI" => new AzureOpenAIClient(
                    new Uri(Require(configuration, $"{section}:Endpoint")),
                    new ApiKeyCredential(Require(configuration, $"{section}:ApiKey")))
                .GetEmbeddingClient(model)
                .AsIEmbeddingGenerator(),

            "OpenAI" => new OpenAIClient(new ApiKeyCredential(Require(configuration, $"{section}:ApiKey")))
                .GetEmbeddingClient(model)
                .AsIEmbeddingGenerator(),

            // Ollama and Google expose OpenAI-compatible embedding endpoints.
            "Ollama" => new OpenAIClient(
                    new ApiKeyCredential("ollama"),
                    new OpenAIClientOptions { Endpoint = new Uri($"{(configuration[$"{section}:Endpoint"] ?? "http://localhost:11434").TrimEnd('/')}/v1") })
                .GetEmbeddingClient(model)
                .AsIEmbeddingGenerator(),

            "Google" => new OpenAIClient(
                    new ApiKeyCredential(Require(configuration, $"{section}:ApiKey")),
                    new OpenAIClientOptions { Endpoint = new Uri(configuration[$"{section}:Endpoint"] ?? "https://generativelanguage.googleapis.com/v1beta/openai") })
                .GetEmbeddingClient(model)
                .AsIEmbeddingGenerator(),

            _ => throw new InvalidOperationException($"Unsupported embedding vendor '{vendor}'.")
        };

        _logger.LogInformation("[Embeddings] Using vendor '{Vendor}', model '{Model}'.", vendor, model);
    }

    public async Task<float[]> EmbedAsync(string text, CancellationToken ct = default) =>
        (await EmbedManyAsync([text], ct))[0];

    public async Task<IReadOnlyList<float[]>> EmbedManyAsync(IReadOnlyList<string> texts, CancellationToken ct = default)
    {
        var result = new float[texts.Count][];
        var missing = new List<(int Index, string Key, string Text)>();

        for (int i = 0; i < texts.Count; i++)
        {
            string key = Hash(texts[i]);
            if (_cache.TryGetValue(key, out var cached))
                result[i] = cached;
            else
                missing.Add((i, key, texts[i]));
        }

        if (missing.Count > 0)
        {
            var embeddings = await _generator.GenerateAsync(missing.Select(m => m.Text).ToList(), cancellationToken: ct);
            for (int i = 0; i < missing.Count; i++)
            {
                float[] vector = embeddings[i].Vector.ToArray();
                _cache[missing[i].Key] = vector;
                result[missing[i].Index] = vector;
            }
        }

        return result;
    }

    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static string Require(IConfiguration configuration, string key) =>
        configuration[key] ?? throw new InvalidOperationException($"{key} is not configured.");
}
