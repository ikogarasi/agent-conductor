using AgentConductor.Application.Plugins.Attributes;
using AgentConductor.Application.Plugins.Interfaces;
using AgentConductor.Domain.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.SemanticKernel;
using System.Reflection;

namespace AgentConductor.Application.Plugins.Registry;

public class PluginRegistry(IServiceProvider _serviceProvider) : IPluginRegistry
{
    public PluginInstance GetPlugin(string name, IPluginConfig pluginConfig)
    {
        Type pluginType = GetPluginByName(name)
            ?? throw new InvalidOperationException($"Plugin '{name}' was not found.");

        ConstructorInfo[] constructors = pluginType.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        List<object> parameters = [];
        CheckAndExtendConstructorParameters(parameters, constructors, pluginConfig);
        object instance = ActivatorUtilities.CreateInstance(_serviceProvider, pluginType, [.. parameters]);

        return new PluginInstance(name, instance, KernelPluginFactory.CreateFromObject(instance, name));
    }

    private static void CheckAndExtendConstructorParameters(List<object> parameters, ConstructorInfo[] constructros, object parameter)
    {
        if (parameter != null &&
            constructros.Any(ctor => ctor.GetParameters().Any(param => param.ParameterType.IsAssignableFrom(parameter.GetType()))))
        {
            parameters.Add(parameter);
        }
    }

    private static Type GetPluginByName(string pluginName)
        => Assembly.GetExecutingAssembly()
            .GetTypes()
            .FirstOrDefault(t => t.GetCustomAttribute<PluginAttribute>()?.Name
                .Equals(pluginName, StringComparison.OrdinalIgnoreCase) == true
            );
}
