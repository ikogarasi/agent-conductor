namespace AgentConductor.Application.Interfaces;

public interface IGeneratedFileCollector
{
    void Add(string fileName, string filePath, string content);
    IReadOnlyList<GeneratedFile> GetAll();
}

public record GeneratedFile(string FileName, string FilePath, string Content);
