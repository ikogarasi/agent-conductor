namespace AgentConductor.Domain.Interfaces
{
    public interface IPluginConfig
    {
        public string Name { get; set; }

        public string Description { get; set; }

        public string[] GetModels() => [];
    }
}
