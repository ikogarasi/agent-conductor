using AgentConductor.Application.Features.Abstractions.Messaging;
using AgentConductor.Application.Features.Commands;
using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Requests;
using AgentConductor.Application.Responses;
using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;
using AgentConductor.Domain.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace AgentConductorApi.Controllers;

[Route("api/[controller]")]
[ApiController]
public class OrchestrationController(
    ICommandHandler<InvokeOrchestrationCommand, OrchestrationResponse> _handler,
    IAgentConfigProvider _configProvider,
    IOrchestrationTaskRepository _tasks,
    IOrchestratorLogRepository _logs,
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
            Strategy = a.Type == AgentType.Dynamic ? "Dynamic" : a.MultiAgentStrategy.ToString(),
            a.Vendor,
            a.ModelName,
            a.Instructions,
            Capabilities = string.IsNullOrWhiteSpace(a.Capabilities) ? null : a.Capabilities,
            FallbackAgent = string.IsNullOrWhiteSpace(a.FallbackAgent) ? null : a.FallbackAgent,
            ChildAgents = a.Agents,
            Plugins = a.Plugins.Select(p => p.Name).ToArray()
        });

        return Ok(agents);
    }

    /// <summary>Dynamic task with its subtask graph and every execution step (the subtask tree for the UI).</summary>
    [HttpGet("Tasks/{id:guid}")]
    public async Task<IActionResult> GetTask(Guid id, CancellationToken cancellationToken)
    {
        OrchestrationTask? task = await _tasks.GetByIdAsync(id, cancellationToken);
        if (task is null)
            return NotFound(new { error = $"Task '{id}' not found." });

        var subtasksById = task.Subtasks.ToDictionary(s => s.Id, s => s.Key);
        return Ok(new
        {
            task.Id,
            task.SessionId,
            task.OrchestratorName,
            task.Strategy,
            task.Description,
            task.Status,
            task.FinalResult,
            task.CreatedAt,
            task.CompletedAt,
            Subtasks = task.Subtasks.OrderBy(s => s.Order).Select(s => new
            {
                s.Id,
                s.Key,
                s.Order,
                s.Description,
                s.RequiredCapabilities,
                s.ExpectedOutput,
                DependsOn = s.DependsOn.Select(d => subtasksById.GetValueOrDefault(d, d.ToString())).ToArray(),
                ParentSubtask = s.ParentSubtaskId is { } p ? subtasksById.GetValueOrDefault(p, p.ToString()) : null,
                s.Status,
                s.AssignedAgentName,
                s.Attempt,
                s.Output,
                s.FailureReason,
                Steps = s.ExecutionSteps.OrderBy(e => e.StartedAt).Select(e => new
                {
                    e.Id,
                    e.AgentName,
                    e.Success,
                    e.ErrorMessage,
                    e.StartedAt,
                    e.FinishedAt,
                    DurationMs = e.FinishedAt is { } f ? (f - e.StartedAt).TotalMilliseconds : (double?)null,
                    e.InputTokens,
                    e.OutputTokens,
                    e.Input,
                    e.Output
                })
            })
        });
    }

    /// <summary>Orchestrator decision log with the rationale for every decision, in chronological order.</summary>
    [HttpGet("Tasks/{id:guid}/Log")]
    public async Task<IActionResult> GetTaskLog(Guid id, CancellationToken cancellationToken)
    {
        OrchestrationTask? task = await _tasks.GetByIdAsync(id, cancellationToken);
        if (task is null)
            return NotFound(new { error = $"Task '{id}' not found." });

        var subtasksById = task.Subtasks.ToDictionary(s => s.Id, s => s.Key);
        IReadOnlyList<OrchestratorLog> log = await _logs.GetByTaskAsync(id, cancellationToken);

        return Ok(log.Select(l => new
        {
            l.Id,
            l.Timestamp,
            l.DecisionType,
            SubtaskKey = l.SubtaskId is { } s ? subtasksById.GetValueOrDefault(s, s.ToString()) : null,
            l.Rationale,
            Payload = l.PayloadJson is null ? null : System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement?>(l.PayloadJson)
        }));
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
