using AgentConductor.Application.Plugins.Attributes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using System.ComponentModel;
using System.Text.Json;

namespace AgentConductor.Application.Plugins.Implementations;

[Plugin("WebSearch")]
[Description("Searches the web for information using SerpAPI (Google search).")]
public class WebSearchPlugin(ILogger<WebSearchPlugin> _logger, IConfiguration _configuration)
{
    private static readonly HttpClient HttpClient = new();

    [KernelFunction("Search")]
    [Description("Searches the web and returns relevant results for the given query.")]
    public async Task<string> SearchAsync(
        [Description("The search query")] string query,
        [Description("The location to search from, e.g. 'United States', 'Poland', 'Spain'. Defaults to 'United States' if not specified.")] string location = "United States",
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("[WebSearch] Executing SerpAPI search for query: '{Query}', location: '{Location}'.", query, location);
        try
        {
            string? apiKey = _configuration["SerpApiSearch:ApiKey"];
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                _logger.LogInformation("[WebSearch] SerpApiSearch:ApiKey is not set; skipping live search for '{Query}'.", query);
                return "Web search is not configured. Do not retry the search. Complete the task from your own knowledge and state that live sources were not consulted.";
            }

            string endpointTemplate = _configuration["SerpApiSearch:Endpoint"]
                ?? throw new InvalidOperationException("SerpApiSearch:Endpoint is not configured.");

            string encoded = Uri.EscapeDataString(query);
            string encodedLocation = Uri.EscapeDataString(location);
            string url = endpointTemplate
                .Replace("{query}", encoded)
                .Replace("{location}", encodedLocation)
                + $"&api_key={apiKey}&num=5";

            HttpResponseMessage response = await HttpClient.GetAsync(url, cancellationToken);
            response.EnsureSuccessStatusCode();

            using JsonDocument doc = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);

            var results = new List<string>();

            // Organic results
            if (doc.RootElement.TryGetProperty("organic_results", out JsonElement organicResults))
            {
                foreach (JsonElement item in organicResults.EnumerateArray().Take(5))
                {
                    string title = item.TryGetProperty("title", out JsonElement t) ? t.GetString() ?? "" : "";
                    string snippet = item.TryGetProperty("snippet", out JsonElement s) ? s.GetString() ?? "" : "";
                    string link = item.TryGetProperty("link", out JsonElement l) ? l.GetString() ?? "" : "";
                    results.Add($"- {title}: {snippet} ({link})");
                }
            }

            // Answer box if available
            if (doc.RootElement.TryGetProperty("answer_box", out JsonElement answerBox))
            {
                string answer = answerBox.TryGetProperty("answer", out JsonElement a) ? a.GetString() ?? "" : "";
                string snippet = answerBox.TryGetProperty("snippet", out JsonElement s) ? s.GetString() ?? "" : "";
                string text = !string.IsNullOrWhiteSpace(answer) ? answer : snippet;
                if (!string.IsNullOrWhiteSpace(text))
                    results.Insert(0, $"[Answer Box]: {text}");
            }

            _logger.LogInformation("[WebSearch] Search for '{Query}' returned {Count} result(s).", query, results.Count);
            return results.Count > 0
                ? string.Join("\n", results)
                : $"No results found for '{query}'.";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[WebSearch] Search failed for query '{Query}'.", query);
            return $"Search failed: {ex.Message}";
        }
    }
}
