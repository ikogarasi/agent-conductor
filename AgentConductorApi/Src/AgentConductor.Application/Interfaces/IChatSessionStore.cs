using Microsoft.SemanticKernel.ChatCompletion;

namespace AgentConductor.Application.Interfaces;

public interface IChatSessionStore
{
    ChatHistory GetOrCreate(string sessionId);

    string CreateSession();
}
