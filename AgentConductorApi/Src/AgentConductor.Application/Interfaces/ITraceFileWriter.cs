using AgentConductor.Application.Responses;

namespace AgentConductor.Application.Interfaces;

public interface ITraceFileWriter
{
    void Write(string sessionId, IReadOnlyList<AgentMessage> messages, OrchestrationTrace trace);
}
