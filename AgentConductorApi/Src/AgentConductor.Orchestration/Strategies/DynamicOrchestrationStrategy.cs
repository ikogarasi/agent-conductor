using System.Diagnostics;
using System.Text;
using AgentConductor.Orchestration.Tools;
using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;
using AgentConductor.Domain.Interfaces;
using AgentConductor.Orchestration.Execution;
using AgentConductor.Orchestration.Llm;
using AgentConductor.Orchestration.Logging;
using AgentConductor.Orchestration.Planning;
using AgentConductor.Orchestration.Registry;
using AgentConductor.Orchestration.Routing;
using AgentConductor.Orchestration.Verification;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AgentConductor.Orchestration.Strategies;

/// <summary>
/// Plan -> Execute -> Verify -> Replan.
/// The planner builds a DAG once; ready nodes run in parallel; each result is verified; a node that keeps
/// failing triggers a local re-plan of its subgraph while finished, independent branches are kept.
/// Every decision is written through <see cref="IDecisionLog"/>.
/// </summary>
public sealed class DynamicOrchestrationStrategy(
    ITaskPlanner _planner,
    IAgentRegistry _registry,
    IDynamicRouter _router,
    ISubtaskExecutor _executor,
    ISubtaskVerifier _verifier,
    IOrchestratorLogger _decisionLogger,
    IOrchestrationTaskRepository _tasks,
    IStructuredLlmClient _llm,
    IOptions<DynamicOrchestrationOptions> _options,
    ILogger<DynamicOrchestrationStrategy> _logger) : IOrchestrationStrategy
{
    public string Name => "Dynamic";

    public bool CanHandle(AgentConfig config) => config.Type == AgentType.Dynamic;

    public async Task<OrchestrationResult> ExecuteAsync(OrchestrationContext context, CancellationToken ct)
    {
        var options = _options.Value;
        var config = context.Config;
        var trace = context.Trace;
        var target = new LlmTarget(config.Vendor, config.ModelName);
        using var toolScope = PluginScope.Begin(config.Plugins.Select(p => p.Name));

        var task = new OrchestrationTask
        {
            SessionId = context.SessionId,
            OrchestratorName = config.Name,
            Description = context.TaskText,
            Strategy = Name,
            Status = OrchestrationTaskStatus.Planning
        };
        await _tasks.AddAsync(task, ct);
        IDecisionLog log = _decisionLogger.For(task.Id, trace);

        trace?.AddStep("dynamic_start", config.Name, $"TaskId={task.Id}. Initialising agent pool and planning.", 0, 0, 0);
        await _registry.InitializeAsync(config, context.SessionId, ct);

        // ---- Plan ----
        (TaskGraph graph, bool concatenate) = await PlanAsync(task, target, log, ct);
        task.Status = OrchestrationTaskStatus.Executing;
        await _tasks.SaveAsync(task, ct);

        // ---- Execute / Verify / Replan ----
        int replans = 0;
        string? terminalFailure = null;

        while (!graph.IsComplete)
        {
            var ready = graph.GetReady();
            if (ready.Count == 0)
            {
                terminalFailure = "No subtask is ready and the graph is not complete.";
                break;
            }

            foreach (var s in ready) s.Status = SubtaskStatus.Running;
            await _tasks.SaveAsync(task, ct);

            await Parallel.ForEachAsync(ready,
                new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, options.MaxParallelism), CancellationToken = ct },
                async (subtask, token) => await RunNodeAsync(task, graph, subtask, context, target, log, token));

            await _tasks.SaveAsync(task, ct);

            foreach (var failed in graph.Failed)
            {
                // A sibling's re-plan may already have superseded this node.
                if (failed.Status != SubtaskStatus.Failed) continue;

                if (replans >= options.MaxReplansPerTask)
                {
                    terminalFailure = $"Subtask '{failed.Key}' failed and the re-planning budget ({options.MaxReplansPerTask}) is exhausted: {failed.FailureReason}";
                    break;
                }

                replans++;
                if (!await ReplanAsync(task, graph, failed, target, log, replans, ct))
                {
                    terminalFailure = $"Re-planning after failure of '{failed.Key}' produced an invalid graph.";
                    break;
                }
            }

            if (terminalFailure is not null) break;
            await _tasks.SaveAsync(task, ct);
        }

        // ---- Aggregate ----
        var messages = new List<ChatMessageContent>();
        foreach (var s in graph.Active.Where(s => s.Status == SubtaskStatus.Succeeded).OrderBy(s => s.Order))
            messages.Add(new ChatMessageContent(AuthorRole.Assistant, $"[{s.Key}] {s.Output}") { AuthorName = s.AssignedAgentName ?? config.Name });

        if (terminalFailure is null)
        {
            task.FinalResult = await AggregateAsync(task, graph, concatenate, target, log, trace, ct);
            task.Status = OrchestrationTaskStatus.Completed;
        }
        else
        {
            task.FinalResult = BuildPartialResult(graph, terminalFailure);
            task.Status = OrchestrationTaskStatus.Failed;
            _logger.LogWarning("[Dynamic] Task {TaskId} failed: {Reason}", task.Id, terminalFailure);
        }

        task.CompletedAt = DateTime.UtcNow;
        await _tasks.SaveAsync(task, ct);
        messages.Add(new ChatMessageContent(AuthorRole.Assistant, task.FinalResult) { AuthorName = config.Name });

        trace?.AddStep("dynamic_complete", config.Name,
            $"Status={task.Status}, subtasks={graph.Active.Count} (+{task.Subtasks.Count - graph.Active.Count} superseded), replans={replans}, dynamic agents created={_registry.DynamicAgentsCreatedThisRun}.",
            0, 0, 0);

        return new OrchestrationResult([.. messages], task.Id);
    }

    private async Task<(TaskGraph Graph, bool Concatenate)> PlanAsync(OrchestrationTask task, LlmTarget target, IDecisionLog log, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        TaskPlan plan = await _planner.PlanAsync(target, task.Description, ct);

        List<Subtask> subtasks;
        TaskGraph graph;
        bool concatenate = string.Equals(plan.Assembly?.Trim(), "concatenate", StringComparison.OrdinalIgnoreCase);
        try
        {
            subtasks = PlanMaterializer.Materialize(plan, task.Id);
            task.Subtasks.AddRange(subtasks);
            graph = new TaskGraph(task.Subtasks);
        }
        catch (InvalidTaskGraphException ex)
        {
            // An unusable graph must not kill the request: run the whole task as a single node.
            _logger.LogWarning(ex, "[Dynamic] Planner produced an invalid graph; falling back to one subtask.");
            task.Subtasks.Clear();
            task.Subtasks.Add(new Subtask
            {
                TaskId = task.Id, Key = "s1", Description = task.Description,
                RequiredCapabilities = "General-purpose assistant able to complete the task end to end.",
                ExpectedOutput = "A complete answer to the task."
            });
            graph = new TaskGraph(task.Subtasks);
            plan.Rationale += $" [Graph invalid: {string.Join(" ", ex.Errors)} - collapsed to a single subtask.]";
            concatenate = false;
        }

        await log.LogAsync(OrchestratorDecisionType.Decomposition,
            $"Decomposed into {graph.Active.Count} subtask(s): {string.Join(", ", graph.Active.Select(s => $"{s.Key}{DepsText(s, graph)}"))}. {plan.Rationale}",
            payload: new { Plan = plan }, elapsedMs: sw.Elapsed.TotalMilliseconds, ct: ct);

        return (graph, concatenate);
    }

    private async Task RunNodeAsync(
        OrchestrationTask task, TaskGraph graph, Subtask subtask, OrchestrationContext context,
        LlmTarget target, IDecisionLog log, CancellationToken ct)
    {
        var options = _options.Value;
        var predecessors = graph.PredecessorsOf(subtask);
        string? failureContext = subtask.FailureReason;

        RoutingDecision? route = await _router.RouteAsync(
            new RoutingRequest(target, context.Config, subtask, context.SessionId, _registry, log), ct);

        if (route is null)
        {
            Fail(subtask, "No agent could be provided for this subtask.");
            return;
        }

        subtask.AssignedAgentId = route.Agent.IsDynamicallyCreated ? route.Agent.Id : null;
        subtask.AssignedAgentName = route.Agent.Name;

        for (int attempt = 0; attempt <= options.MaxRetriesPerSubtask; attempt++)
        {
            subtask.Attempt++;
            var sw = Stopwatch.StartNew();
            ExecutionStep step = await _executor.ExecuteAsync(
                new SubtaskExecutionRequest(subtask, route.Agent, predecessors, failureContext, _registry), ct);

            VerificationResult verification = step.Success
                ? await _verifier.VerifyAsync(subtask, step.Output ?? string.Empty, target, ct)
                : VerificationResult.Fail("execution", step.ErrorMessage ?? "Agent invocation failed.");

            step.Success = verification.Passed;
            if (!verification.Passed && step.ErrorMessage is null)
                step.ErrorMessage = verification.Reason;
            lock (subtask.ExecutionSteps) subtask.ExecutionSteps.Add(step);

            context.Trace?.AddStep("subtask_executed", route.Agent.Name,
                $"[{subtask.Key}] attempt {subtask.Attempt} by '{route.Agent.Name}': {(verification.Passed ? "OK" : "FAILED")} ({step.Output?.Length ?? 0} chars, tokens {step.InputTokens}in/{step.OutputTokens}out). Preview: {SingleAgentStrategy.Preview(step.Output ?? step.ErrorMessage ?? string.Empty)}",
                sw.Elapsed.TotalMilliseconds, step.InputTokens, step.OutputTokens);

            await log.LogAsync(OrchestratorDecisionType.Verification,
                $"[{subtask.Key}] attempt {subtask.Attempt} {(verification.Passed ? "passed" : "failed")} {verification.Method} verification: {verification.Reason}",
                subtask.Id, route.Agent.Name, new { verification.Method, verification.Passed, subtask.Attempt }, ct: ct);

            if (verification.Passed)
            {
                subtask.Output = step.Output;
                subtask.FailureReason = null;
                subtask.Status = SubtaskStatus.Succeeded;
                return;
            }

            failureContext = verification.Reason;
        }

        Fail(subtask, failureContext ?? "Verification failed.");
    }

    private async Task<bool> ReplanAsync(
        OrchestrationTask task, TaskGraph graph, Subtask failed, LlmTarget target, IDecisionLog log, int replanNumber, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var succeeded = graph.Active.Where(s => s.Status == SubtaskStatus.Succeeded).ToList();
        var superseded = new List<Subtask> { failed };
        superseded.AddRange(graph.GetDescendants(failed.Id));

        // An invalid replacement graph (for example a dependency on a superseded node) is a planner slip, not a reason
        // to abandon the task: the planner gets the validation error once and may correct itself.
        string? feedback = null;
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            TaskPlan plan = await _planner.ReplanAsync(target,
                new ReplanRequest(
                    task.Description,
                    failed,
                    failed.FailureReason ?? "unknown",
                    succeeded,
                    superseded,
                    task.Subtasks.Select(s => s.Key).ToList(),
                    feedback), ct);

            try
            {
                var replacement = PlanMaterializer.Materialize(plan, task.Id, task.Subtasks);
                var pruned = graph.PruneDeadDependencies(failed, replacement);
                graph.ReplaceSubgraph(failed, replacement);
                if (pruned.Count > 0)
                    plan.Rationale += $" [Dropped {pruned.Count} dependency(ies) on superseded nodes: {string.Join(", ", pruned.Select(p => $"{p.Node}->{task.Subtasks.FirstOrDefault(s => s.Id == p.Dependency)?.Key}"))}.]";

                await log.LogAsync(OrchestratorDecisionType.Replanning,
                    $"Re-plan #{replanNumber}: '{failed.Key}' failed ({failed.FailureReason}); superseded [{string.Join(", ", superseded.Select(s => s.Key))}], added [{string.Join(", ", replacement.Select(r => $"{r.Key}{DepsText(r, graph)}"))}]; {succeeded.Count} completed subtask(s) preserved. {plan.Rationale}",
                    failed.Id, payload: new { Plan = plan, Superseded = superseded.Select(s => s.Key) }, elapsedMs: sw.Elapsed.TotalMilliseconds, ct: ct);
                return true;
            }
            catch (InvalidTaskGraphException ex)
            {
                feedback = ReadableErrors(ex, task.Subtasks);
                await log.LogAsync(OrchestratorDecisionType.Replanning,
                    $"Re-plan #{replanNumber} for '{failed.Key}' rejected{(attempt == 1 ? "; asking the planner to correct it once" : string.Empty)}: {feedback}",
                    failed.Id, payload: new { Plan = plan }, elapsedMs: sw.Elapsed.TotalMilliseconds, ct: ct);
            }
        }

        return false;
    }

    /// <summary>Graph errors name nodes by id; the planner and the decision log only know keys.</summary>
    private static string ReadableErrors(InvalidTaskGraphException ex, IEnumerable<Subtask> subtasks)
    {
        string text = string.Join(" ", ex.Errors);
        foreach (Subtask s in subtasks)
            text = text.Replace(s.Id.ToString(), s.Key, StringComparison.OrdinalIgnoreCase);
        return text;
    }

    private async Task<string> AggregateAsync(
        OrchestrationTask task, TaskGraph graph, bool concatenate, LlmTarget target, IDecisionLog log,
        Application.Responses.OrchestrationTraceBuilder? trace, CancellationToken ct)
    {
        var sinks = graph.Sinks();
        if (sinks.Count == 1)
        {
            await log.LogAsync(OrchestratorDecisionType.Aggregation,
                $"Single sink '{sinks[0].Key}'; its output is the final result.", sinks[0].Id, sinks[0].AssignedAgentName ?? string.Empty, ct: ct);
            return sinks[0].Output ?? string.Empty;
        }

        if (concatenate)
        {
            // The planner declared the deliverable to be the per-item outputs one after another: joining them needs no model
            // call, and re-generating thousands of tokens of finished text through the aggregator would only add latency.
            await log.LogAsync(OrchestratorDecisionType.Aggregation,
                $"Concatenated {sinks.Count} sink outputs [{string.Join(", ", sinks.Select(s => s.Key))}] without a model call (planner assembly = concatenate).",
                payload: new { Sinks = sinks.Select(s => s.Key), Mode = "concatenate" }, ct: ct);
            return string.Join(Environment.NewLine + Environment.NewLine, sinks.Select(s => (s.Output ?? string.Empty).Trim()));
        }

        var sw = Stopwatch.StartNew();
        var sb = new StringBuilder();
        sb.AppendLine("Combine the results of the completed subtasks into ONE final answer to the user's task. Keep all substantive content, remove duplication, do not add new facts.");
        sb.AppendLine();
        sb.AppendLine("TASK:");
        sb.AppendLine(task.Description);
        sb.AppendLine();
        sb.AppendLine("RESULTS:");
        foreach (var s in sinks)
        {
            sb.AppendLine($"--- [{s.Key}] {s.Description}");
            sb.AppendLine(s.Output);
        }

        string result = await _llm.CompleteTextAsync(target, string.Empty, sb.ToString(), ct);
        await log.LogAsync(OrchestratorDecisionType.Aggregation,
            $"Aggregated {sinks.Count} sink outputs [{string.Join(", ", sinks.Select(s => s.Key))}] into the final result.",
            payload: new { Sinks = sinks.Select(s => s.Key) }, elapsedMs: sw.Elapsed.TotalMilliseconds, ct: ct);
        return result;
    }

    private static void Fail(Subtask subtask, string reason)
    {
        subtask.Status = SubtaskStatus.Failed;
        subtask.FailureReason = reason;
    }

    private static string BuildPartialResult(TaskGraph graph, string failure)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"The task could not be completed: {failure}");
        var done = graph.Active.Where(s => s.Status == SubtaskStatus.Succeeded).ToList();
        if (done.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Completed partial results:");
            foreach (var s in done)
            {
                sb.AppendLine($"--- [{s.Key}] {s.Description}");
                sb.AppendLine(s.Output);
            }
        }
        return sb.ToString();
    }

    private static string DepsText(Subtask s, TaskGraph graph)
    {
        var preds = graph.PredecessorsOf(s);
        return preds.Count == 0 ? string.Empty : $"<-[{string.Join(",", preds.Select(p => p.Key))}]";
    }
}
