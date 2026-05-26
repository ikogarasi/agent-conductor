namespace AgentConductor.Application.Plugins.Attributes;

[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public class PluginAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}
