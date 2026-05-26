using AgentConductor.Application.Plugins.Attributes;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using System.ComponentModel;
using System.Net;
using System.Text.RegularExpressions;

namespace AgentConductor.Application.Plugins.Implementations;

[Plugin("WebFetch")]
[Description("Fetches and extracts plain text content from a URL.")]
public class WebFetchPlugin(ILogger<WebFetchPlugin> _logger)
{
    private static readonly HttpClient HttpClient = new(new HttpClientHandler
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
    })
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    [KernelFunction("Fetch")]
    [Description("Downloads a webpage and returns its plain text content, stripped of HTML tags. Useful for reading documentation pages, benchmark results, or articles found via WebSearch.")]
    public async Task<string> FetchAsync(
        [Description("The full URL to fetch, e.g. 'https://qdrant.tech/benchmarks/'")] string url,
        [Description("Maximum number of characters to return. Defaults to 4000.")] int maxChars = 4000,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("[WebFetch] Fetching URL: '{Url}'.", url);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("User-Agent", "Mozilla/5.0 (compatible; AgentConductor/1.0)");
            request.Headers.Add("Accept", "text/html,application/xhtml+xml");

            using HttpResponseMessage response = await HttpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();

            string html = await response.Content.ReadAsStringAsync(cancellationToken);
            string text = StripHtml(html);

            if (text.Length > maxChars)
                text = text[..maxChars] + $"\n... [truncated at {maxChars} chars]";

            _logger.LogInformation("[WebFetch] Fetched '{Url}': {Length} chars returned.", url, text.Length);
            return text;
        }
        catch (TaskCanceledException)
        {
            return $"Fetch timed out for: {url}";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[WebFetch] Failed to fetch '{Url}'.", url);
            return $"Fetch failed: {ex.Message}";
        }
    }

    private static string StripHtml(string html)
    {
        // Remove scripts, styles, and their content
        html = Regex.Replace(html, @"<(script|style)[^>]*>[\s\S]*?</\1>", " ", RegexOptions.IgnoreCase);
        // Remove all remaining tags
        html = Regex.Replace(html, @"<[^>]+>", " ");
        // Decode HTML entities
        html = WebUtility.HtmlDecode(html);
        // Collapse whitespace
        html = Regex.Replace(html, @"\s{2,}", " ").Trim();
        return html;
    }
}
