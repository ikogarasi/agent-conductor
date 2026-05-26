using AgentConductor.Application.Interfaces;
using Microsoft.SemanticKernel.ChatCompletion;
using System.Collections.Concurrent;

namespace AgentConductor.Infrastructure;

public class InMemoryChatSessionStore : IChatSessionStore
{
    private readonly ConcurrentDictionary<string, ChatHistory> _sessions = new();

    public ChatHistory GetOrCreate(string sessionId)
        => _sessions.GetOrAdd(sessionId, _ => []);

    public string CreateSession()
    {
        string sessionId = Guid.NewGuid().ToString("N");
        _sessions.TryAdd(sessionId, []);
        return sessionId;
    }
}
