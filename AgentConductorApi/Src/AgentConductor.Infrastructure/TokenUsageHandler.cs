using System.Text.Json;
using AgentConductor.Application.Responses;

namespace AgentConductor.Infrastructure;

/// <summary>
/// Reads the "usage" block of every chat-completion response and reports it to the ambient <see cref="LlmCallCounter"/>.
/// Semantic Kernel hides the intermediate model calls of an automatic tool-calling loop, so counting at the HTTP layer
/// is the only place where every billed round-trip is visible, for every strategy alike.
/// </summary>
internal sealed class TokenUsageHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response = await base.SendAsync(request, cancellationToken);

        bool chatCall = request.RequestUri?.AbsolutePath.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase) == true;
        if (!chatCall || !response.IsSuccessStatusCode || response.Content is null)
            return response;

        try
        {
            await response.Content.LoadIntoBufferAsync(cancellationToken);
            string body = await response.Content.ReadAsStringAsync(cancellationToken);
            using JsonDocument doc = JsonDocument.Parse(body);
            int input = 0, output = 0;
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("usage", out JsonElement usage)
                && usage.ValueKind == JsonValueKind.Object)
            {
                input = Read(usage, "prompt_tokens", "input_tokens");
                output = Read(usage, "completion_tokens", "output_tokens");
            }

            LlmCallCounter.RecordHttp(input, output);
        }
        catch (JsonException)
        {
            // Not a JSON body (for example a stream): leave the response untouched and uncounted.
        }

        return response;
    }

    private static int Read(JsonElement usage, params string[] names)
    {
        foreach (string name in names)
        {
            if (usage.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int n))
                return n;
        }

        return 0;
    }
}
