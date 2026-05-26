using AgentConductor.Application.Interfaces;

namespace AgentConductor.Infrastructure;

public class GeneratedFileCollector : IGeneratedFileCollector
{
    private readonly List<GeneratedFile> _files = [];

    public void Add(string fileName, string filePath, string content)
        => _files.Add(new GeneratedFile(fileName, filePath, content));

    public IReadOnlyList<GeneratedFile> GetAll() => _files;
}
