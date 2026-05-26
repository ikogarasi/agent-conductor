using AgentConductor.Application.Features.Abstractions.Messaging;
using AgentConductor.Application.Features.Commands;
using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Requests;
using AgentConductor.Application.Responses;
using Microsoft.AspNetCore.Mvc;

namespace AgentConductorApi.Controllers;

[Route("api/[controller]")]
[ApiController]
public class OrchestrationController(
    ICommandHandler<InvokeOrchestrationCommand, OrchestrationResponse> _handler,
    IAgentConfigProvider _configProvider,
    ILogger<OrchestrationController> _logger) : ControllerBase
{
    private static readonly string OutputDirectory = Path.Combine(
        AppContext.BaseDirectory, "output");

    [HttpPost("Invoke")]
    public async Task<IActionResult> InvokeOrchestration(
        [FromBody] OrchestrationRequest request,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation("Received orchestration request for agent '{AgentName}', session '{SessionId}', verbose={Verbose}.",
            request.AgentName, request.SessionId ?? "new", request.Verbose);

        var command = new InvokeOrchestrationCommand(
            request.AgentName,
            request.Message,
            request.SessionId,
            request.Verbose);

        OrchestrationResponse response = await _handler.Handle(command, cancellationToken);

        _logger.LogInformation("Orchestration response for session '{SessionId}': {Count} message(s).",
            response.SessionId, response.Messages.Count);

        return Ok(response);
    }

    [HttpGet("Agents")]
    public IActionResult GetAgents()
    {
        var agents = _configProvider.GetAll().Values.Select(a => new
        {
            a.Name,
            Type = a.Type.ToString(),
            Strategy = a.MultiAgentStrategy.ToString(),
            a.Vendor,
            a.ModelName,
            a.Instructions,
            ChildAgents = a.Agents,
            Plugins = a.Plugins.Select(p => p.Name).ToArray()
        });

        return Ok(agents);
    }

    [HttpGet("Files/{fileName}")]
    public IActionResult DownloadFile(string fileName)
    {
        string sanitized = string.Concat(fileName.Split(Path.GetInvalidFileNameChars()));
        string filePath = Path.Combine(OutputDirectory, sanitized);

        if (!System.IO.File.Exists(filePath))
            return NotFound(new { error = $"File '{fileName}' not found." });

        string content = System.IO.File.ReadAllText(filePath);
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(content);
        return File(bytes, "application/octet-stream", sanitized);
    }
}
