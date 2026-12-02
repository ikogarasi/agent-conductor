using System.Text;
using AgentConductor.Domain.Entities;
using AgentConductor.Orchestration.Registry;
using AgentConductor.Orchestration.Verification;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.ChatCompletion;
using AgentDefinition = AgentConductor.Domain.Entities.AgentDefinition;

namespace AgentConductor.Orchestration.Execution;

public sealed record SubtaskExecutionRequest(
    Subtask Subtask,
    AgentDefinition Agent,
    IReadOnlyList<Subtask> Predecessors,
    string? FailureContext,
    IAgentRegistry Registry);

/// <summary>Runs one subtask on one agent and records the attempt as an <see cref="ExecutionStep"/>.</summary>
public interface ISubtaskExecutor
{
    Task<ExecutionStep> ExecuteAsync(SubtaskExecutionRequest request, CancellationToken ct);
}

/// <summary>
/// Variable binding: the agent receives the subtask, its expected output and ONLY the outputs of its direct
/// predecessors in the graph, not the whole execution history. Each invocation uses a fresh, isolated history.
/// </summary>
public sealed class SubtaskExecutor(
    IAgentInvoker _invoker,
    ILogger<SubtaskExecutor> _logger) : ISubtaskExecutor
{
    public async Task<ExecutionStep> ExecuteAsync(SubtaskExecutionRequest request, CancellationToken ct)
    {
        string input = BuildInput(request.Subtask, request.Predecessors, request.FailureContext);
        var step = new ExecutionStep
        {
            SubtaskId = request.Subtask.Id,
            AgentId = request.Agent.IsDynamicallyCreated ? request.Agent.Id : null,
            AgentName = request.Agent.Name,
            Input = input,
            StartedAt = DateTime.UtcNow
        };

        try
        {
            ChatCompletionAgent agent = await request.Registry.GetOrCreateAgentAsync(request.Agent, ct);
            ChatHistory history = [];
            history.AddUserMessage(input);

            AgentInvocationResult result = await _invoker.InvokeAsync(agent, history, ct);
            step.Output = result.Text;
            step.InputTokens = result.InputTokens;
            step.OutputTokens = result.OutputTokens;
            step.Success = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "[Executor] Agent '{Agent}' failed on subtask '{Key}'.", request.Agent.Name, request.Subtask.Key);
            step.Success = false;
            step.ErrorMessage = ex.Message;
        }

        step.FinishedAt = DateTime.UtcNow;
        return step;
    }

    public static string BuildInput(Subtask subtask, IReadOnlyList<Subtask> predecessors, string? failureContext)
    {
        var sb = new StringBuilder();
        sb.AppendLine("You are executing one subtask of a larger plan. Complete ONLY this subtask.");
        sb.AppendLine();
        sb.AppendLine("SUBTASK:");
        sb.AppendLine(subtask.Description);
        if (!string.IsNullOrWhiteSpace(subtask.ExpectedOutput))
        {
            sb.AppendLine();
            sb.AppendLine("EXPECTED OUTPUT:");
            sb.AppendLine(subtask.ExpectedOutput);
        }

        if (subtask.OutputFields.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("OUTPUT FORMAT:");
            string keys = string.Join(", ", subtask.OutputFields.Select(f => "\"" + f + "\""));
            sb.AppendLine($"Return ONLY a JSON object with these keys (all required): {keys}, plus an optional \"note\" key. No text outside the JSON.");
        }

        if (subtask.VerificationCriteria.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("YOUR RESULT WILL BE CHECKED AGAINST:");
            foreach (string criterion in subtask.VerificationCriteria)
                sb.AppendLine($"- {criterion}");
        }

        sb.AppendLine();
        sb.AppendLine("Never invent facts that a tool should supply (names, prices, availability, schedules) and never present an estimate as data; if your tools return nothing usable, say so.");
        sb.AppendLine("IF A TOOL REPORTS A LIMITATION (no service, sold out, no data) and names or allows an alternative, use the closest feasible alternative and state the deviation from the request in one sentence: in an extra \"note\" key when you return JSON, otherwise in a line starting with NOTE:. If the tool simply does not provide a requested detail (a date, availability, opening hours, a time), do not fail: deliver what the tool returns and state in the note what could not be confirmed. If the source holds fewer items than requested (for example two restaurants instead of three), deliver all of them and say that this is everything available. Answer TASK_FAILED: <reason> only when nothing useful can be delivered.");

        if (predecessors.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("INPUTS FROM COMPLETED SUBTASKS:");
            foreach (var p in predecessors)
            {
                string fields = p.OutputFields.Count > 0 ? $" (fields: {string.Join(", ", p.OutputFields.Select(f => $"{p.Key}.{f}"))})" : string.Empty;
                sb.AppendLine($"--- [{p.Key}] {p.Description}{fields}");
                sb.AppendLine(p.Output ?? string.Empty);
            }
        }

        if (!string.IsNullOrWhiteSpace(failureContext))
        {
            sb.AppendLine();
            sb.AppendLine("A PREVIOUS ATTEMPT AT THIS SUBTASK FAILED:");
            sb.AppendLine(failureContext);
            sb.AppendLine("Do not repeat that failure.");
            sb.AppendLine("Call your tools again and answer only from what they return. If the feedback asks for details the tools do not supply, do NOT make them up or recall them from memory: deliver what the tools return and state in a NOTE what could not be provided.");
        }

        sb.AppendLine();
        sb.AppendLine($"If you cannot complete the subtask, respond with exactly '{DeterministicVerifier.FailureMarker}: <reason>'.");
        return sb.ToString();
    }
}
