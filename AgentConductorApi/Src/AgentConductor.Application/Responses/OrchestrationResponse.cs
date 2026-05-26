using System.Text.Json.Serialization;

namespace AgentConductor.Application.Responses;

public record OrchestrationResponse(
    string SessionId,
    IReadOnlyList<AgentMessage> Messages,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<GeneratedFileResponse>? GeneratedFiles = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    OrchestrationTrace? Trace = null);

public record AgentMessage(
    string AgentName,
    string Content,
    DateTime Timestamp);

public record GeneratedFileResponse(
    string FileName,
    string Content,
    string DownloadUrl);
