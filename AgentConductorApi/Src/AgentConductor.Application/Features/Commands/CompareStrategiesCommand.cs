using AgentConductor.Application.Features.Abstractions.Messaging;
using AgentConductor.Application.Responses;

namespace AgentConductor.Application.Features.Commands;

/// <summary>Runs <paramref name="Message"/> once on each of <paramref name="AgentNames"/> and reports comparable metrics.</summary>
public record CompareStrategiesCommand(
    string Message,
    string? Scenario,
    IReadOnlyList<string> AgentNames) : ICommand<ComparisonResponse>;
