using AgentConductor.Domain.Enums;

namespace AgentConductor.Domain.Entities;

public record Chat(
    int Id,
    int AgentId,
    int SessionId,
    ChatType ChatType
);
