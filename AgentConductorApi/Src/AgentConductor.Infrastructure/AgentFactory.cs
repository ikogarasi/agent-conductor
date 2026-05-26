using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Requests;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.Connectors.OpenAI;

namespace AgentConductor.Infrastructure;

public class AgentFactory(
    IKernelFactory _kernelFactory,
    ILogger<AgentFactory> _logger) : IAgentFactory
{
    public async Task<ChatCompletionAgent> CreateAgent(AgentCreationRequest request)
    {
        _logger.LogInformation("Creating agent '{AgentName}' using vendor '{Vendor}' and model '{Model}'.",
            request.Name, request.Vendor, request.ModelName);

        Kernel kernel = await _kernelFactory.CreateKernelAsync(
            new KernelCreationRequest(request.Vendor, request.ModelName, request.Name, request.Plugins));

        _logger.LogDebug("Agent '{AgentName}' kernel built with {PluginCount} plugin(s).",
            request.Name, kernel.Plugins.Count);

        return new ChatCompletionAgent
        {
            Name = request.Name,
            Instructions = request.Instructions,
            Kernel = kernel,
            Arguments = new KernelArguments(new OpenAIPromptExecutionSettings
            {
                Temperature = 0.7,
                FunctionChoiceBehavior = FunctionChoiceBehavior.Auto()
            })
        };
    }
}
