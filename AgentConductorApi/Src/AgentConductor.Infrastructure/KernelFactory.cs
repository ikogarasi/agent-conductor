using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Plugins;
using AgentConductor.Application.Plugins.Interfaces;
using AgentConductor.Application.Requests;
using AgentConductor.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;

namespace AgentConductor.Infrastructure;

public class KernelFactory(
    IPluginRegistry _pluginRegistry,
    IConfiguration _configuration,
    ILogger<KernelFactory> _logger) : IKernelFactory
{
    public Task<Kernel> CreateKernelAsync(KernelCreationRequest request)
    {
        _logger.LogDebug("Building kernel for agent '{AgentName}' with vendor '{Vendor}', model '{Model}'.",
            request.AgentName, request.AiVendorName, request.ModelName);

        IKernelBuilder kernelBuilder = Kernel.CreateBuilder();

        RegisterChatCompletion(kernelBuilder, request);

        Kernel kernel = kernelBuilder.Build();

        var plugins = CreatePlugins(request).ToList();
        kernel.Plugins.AddRange(plugins);

        _logger.LogInformation("Kernel for agent '{AgentName}' created with plugins: [{Plugins}].",
            request.AgentName, string.Join(", ", plugins.Select(p => p.Name)));

        return Task.FromResult(kernel);
    }

    private void RegisterChatCompletion(IKernelBuilder builder, KernelCreationRequest request)
    {
        string vendor = request.AiVendorName;
        string section = $"AiVendors:{vendor}";

        switch (vendor)
        {
            case "AzureOpenAI":
                string azureEndpoint = _configuration[$"{section}:Endpoint"]
                    ?? throw new InvalidOperationException($"{section}:Endpoint is not configured.");
                string azureApiKey = _configuration[$"{section}:ApiKey"]
                    ?? throw new InvalidOperationException($"{section}:ApiKey is not configured.");
                builder.AddAzureOpenAIChatCompletion(request.ModelName, azureEndpoint, azureApiKey);
                break;

            case "OpenAI":
                string openAiApiKey = _configuration[$"{section}:ApiKey"]
                    ?? throw new InvalidOperationException($"{section}:ApiKey is not configured.");
                builder.AddOpenAIChatCompletion(request.ModelName, openAiApiKey);
                break;

            case "Ollama":
                string ollamaEndpoint = _configuration[$"{section}:Endpoint"] ?? "http://localhost:11434";
                builder.AddOpenAIChatCompletion(
                    request.ModelName,
                    endpoint: new Uri($"{ollamaEndpoint.TrimEnd('/')}/v1"),
                    apiKey: "ollama");
                break;

            case "Google":
                string googleApiKey = _configuration[$"{section}:ApiKey"]
                    ?? throw new InvalidOperationException($"{section}:ApiKey is not configured.");
                string googleEndpoint = _configuration[$"{section}:Endpoint"]
                    ?? "https://generativelanguage.googleapis.com/v1beta/openai";
                builder.AddOpenAIChatCompletion(
                    request.ModelName,
                    endpoint: new Uri(googleEndpoint),
                    apiKey: googleApiKey);
                break;

            default:
                throw new InvalidOperationException($"Unsupported AI vendor: '{vendor}'.");
        }
    }

    private IEnumerable<KernelPlugin> CreatePlugins(KernelCreationRequest request)
    {
        var plugins = new List<KernelPlugin>();

        foreach (IPluginConfig pluginConfig in request.Plugins)
        {
            PluginInstance pluginInstance = _pluginRegistry.GetPlugin(pluginConfig.Name, pluginConfig);
            plugins.Add(pluginInstance.kernelPlugin);
        }

        return plugins;
    }
}
