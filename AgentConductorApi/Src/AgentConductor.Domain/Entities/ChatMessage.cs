namespace AgentConductor.Domain.Entities;

public record ChatMessage(
    int Id,
    int ChatId,
    string Role,
    string Content,
    DateTime Timestamp
);
