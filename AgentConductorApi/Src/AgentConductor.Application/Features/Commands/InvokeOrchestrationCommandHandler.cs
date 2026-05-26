using AgentConductor.Application.Features.Abstractions.Messaging;
using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Requests;
using AgentConductor.Application.Responses;
using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AgentConductor.Application.Features.Commands;

public class InvokeOrchestrationCommandHandler(
    IChatOrchestrator _orchestrator,
    IChatSessionStore _sessionStore,
    IAgentConfigProvider _configProvider,
    IGeneratedFileCollector _fileCollector,
    ITraceFileWriter _traceFileWriter,
    ILogger<InvokeOrchestrationCommandHandler> _logger) : ICommandHandler<InvokeOrchestrationCommand, OrchestrationResponse>
{
    public async Task<OrchestrationResponse> Handle(
        InvokeOrchestrationCommand command,
        CancellationToken cancellationToken)
    {
        string sessionId = command.SessionId ?? _sessionStore.CreateSession();
        ChatHistory history = _sessionStore.GetOrCreate(sessionId);

        _logger.LogInformation("Handling orchestration for agent '{AgentName}', session '{SessionId}', message length: {Length}.",
            command.AgentName, sessionId, command.Message.Length);

        history.AddUserMessage(command.Message);

        AgentConfig config = _configProvider.GetByName(command.AgentName);
        AgentCreationRequest request = new(
            config.Name,
            config.Vendor,
            config.ModelName,
            config.Instructions,
            config.Plugins.Cast<IPluginConfig>().ToList());

        OrchestrationTraceBuilder? traceBuilder = command.Verbose
            ? new OrchestrationTraceBuilder(config.Name, config.MultiAgentStrategy.ToString())
            : null;

        ChatMessageContent[] responses = await _orchestrator.OrchestrateAsync(
            request, history, cancellationToken, traceBuilder);

        foreach (ChatMessageContent response in responses)
        {
            history.Add(response);
        }

        var messages = responses.Select(r => new AgentMessage(
            r.AuthorName,
            r.Content ?? string.Empty,
            DateTime.UtcNow)).ToList();

        var generatedFiles = _fileCollector.GetAll();
        List<GeneratedFileResponse>? files = generatedFiles.Count > 0
            ? generatedFiles.Select(f => new GeneratedFileResponse(
                f.FileName,
                f.Content,
                $"/api/Orchestration/Files/{Uri.EscapeDataString(f.FileName)}")).ToList()
            : null;

        _logger.LogInformation("Orchestration completed for session '{SessionId}' with {Count} message(s), {FileCount} file(s).",
            sessionId, messages.Count, generatedFiles.Count);

        OrchestrationTrace? trace = traceBuilder?.Build();

        if (trace is not null)
            _traceFileWriter.Write(sessionId, messages, trace);

        return new OrchestrationResponse(sessionId, messages, files, trace);
    }
}
