using Microsoft.SemanticKernel;

namespace AgentConductor.Application.Plugins;

public record PluginInstance(
    string Name,
    object Instance,
    KernelPlugin kernelPlugin);