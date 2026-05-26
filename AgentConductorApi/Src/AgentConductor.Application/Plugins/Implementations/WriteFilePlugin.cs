using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Plugins.Attributes;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using System.ComponentModel;

namespace AgentConductor.Application.Plugins.Implementations;

[Plugin("WriteFile")]
[Description("Writes content to a file on disk.")]
public class WriteFilePlugin(ILogger<WriteFilePlugin> _logger, IGeneratedFileCollector _fileCollector)
{
    private static readonly string OutputDirectory = Path.Combine(
        AppContext.BaseDirectory, "output");

    [KernelFunction("Write")]
    [Description("Writes the given content to a file with the specified name. Returns the full path of the created file.")]
    public string Write(
        [Description("The file name, e.g. 'itinerary.txt'")] string fileName,
        [Description("The content to write to the file")] string content)
    {
        try
        {
            Directory.CreateDirectory(OutputDirectory);

            string sanitizedName = string.Concat(fileName.Split(Path.GetInvalidFileNameChars()));
            string filePath = Path.Combine(OutputDirectory, sanitizedName);

            File.WriteAllText(filePath, content);

            _fileCollector.Add(sanitizedName, filePath, content);

            _logger.LogInformation("[WriteFile] File written: '{FilePath}' ({Length} chars).", filePath, content.Length);
            return $"File saved to: {filePath}";
        }
        catch (Exception ex)
        {
            return $"Error writing file: {ex.Message}";
        }
    }

    [KernelFunction("Read")]
    [Description("Reads the content of a previously written file by name.")]
    public string Read(
        [Description("The file name to read")] string fileName)
    {
        try
        {
            string sanitizedName = string.Concat(fileName.Split(Path.GetInvalidFileNameChars()));
            string filePath = Path.Combine(OutputDirectory, sanitizedName);

            return File.Exists(filePath)
                ? File.ReadAllText(filePath)
                : $"File not found: {fileName}";
        }
        catch (Exception ex)
        {
            return $"Error reading file: {ex.Message}";
        }
    }
}
