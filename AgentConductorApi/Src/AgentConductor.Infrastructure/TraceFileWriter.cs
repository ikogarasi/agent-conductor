using AgentConductor.Application.Interfaces;
using AgentConductor.Application.Responses;
using Microsoft.Extensions.Logging;
using System.Text;

namespace AgentConductor.Infrastructure;

public class TraceFileWriter(ILogger<TraceFileWriter> _logger) : ITraceFileWriter
{
    private static readonly string OutputDirectory = Path.Combine(AppContext.BaseDirectory, "output");

    public void Write(string sessionId, IReadOnlyList<AgentMessage> messages, OrchestrationTrace trace)
    {
        try
        {
            Directory.CreateDirectory(OutputDirectory);

            string sanitized = string.Concat(sessionId.Split(Path.GetInvalidFileNameChars()));
            string filePath = Path.Combine(OutputDirectory, $"{sanitized}.txt");

            string content = BuildContent(sessionId, messages, trace);
            File.WriteAllText(filePath, content, Encoding.UTF8);

            _logger.LogInformation("[TraceFileWriter] Trace saved: '{FilePath}' ({Length} chars).", filePath, content.Length);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[TraceFileWriter] Failed to write trace for session '{SessionId}'.", sessionId);
        }
    }

    private static string BuildContent(string sessionId, IReadOnlyList<AgentMessage> messages, OrchestrationTrace trace)
    {
        var sb = new StringBuilder();

        // Header
        sb.AppendLine("═══════════════════════════════════════════════════════════════");
        sb.AppendLine("  ORCHESTRATION TRACE");
        sb.AppendLine("═══════════════════════════════════════════════════════════════");
        sb.AppendLine($"  Session ID    : {sessionId}");
        sb.AppendLine($"  Orchestrator  : {trace.OrchestratorName}");
        sb.AppendLine($"  Strategy      : {trace.Strategy}");
        sb.AppendLine($"  Generated At  : {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
        sb.AppendLine("═══════════════════════════════════════════════════════════════");
        sb.AppendLine();

        // Metrics
        sb.AppendLine("───────────────────────────────────────────────────────────────");
        sb.AppendLine("  METRICS");
        sb.AppendLine("───────────────────────────────────────────────────────────────");
        sb.AppendLine($"  Total elapsed     : {trace.Metrics.TotalElapsedMs} ms");
        sb.AppendLine($"  Total steps       : {trace.Metrics.TotalSteps}");
        sb.AppendLine($"  Agents involved   : {trace.Metrics.AgentsInvolved}");
        sb.AppendLine();
        sb.AppendLine("  Per-agent time:");
        foreach (var (agent, ms) in trace.Metrics.PerAgentMs)
            sb.AppendLine($"    {agent,-30} {ms,10} ms");
        sb.AppendLine();
        sb.AppendLine("  Token usage:");
        sb.AppendLine($"    Total input   : {trace.Metrics.TokenUsage.TotalInputTokens}");
        sb.AppendLine($"    Total output  : {trace.Metrics.TokenUsage.TotalOutputTokens}");
        sb.AppendLine($"    Total         : {trace.Metrics.TokenUsage.TotalTokens}");
        sb.AppendLine();
        if (trace.Metrics.TokenUsage.PerAgent.Count > 0)
        {
            sb.AppendLine("  Per-agent token usage:");
            foreach (var (agent, usage) in trace.Metrics.TokenUsage.PerAgent)
                sb.AppendLine($"    {agent,-30} in={usage.InputTokens,6}  out={usage.OutputTokens,6}  total={usage.TotalTokens,6}");
        }
        sb.AppendLine();

        // Trace steps
        sb.AppendLine("───────────────────────────────────────────────────────────────");
        sb.AppendLine("  TRACE STEPS");
        sb.AppendLine("───────────────────────────────────────────────────────────────");
        foreach (TraceStep step in trace.Steps)
        {
            sb.AppendLine($"  [{step.Order:D3}] {step.Timestamp:HH:mm:ss.fff}  {step.EventType,-22} agent={step.AgentName,-28} elapsed={step.ElapsedMs,8} ms");
            if (step.InputTokens > 0 || step.OutputTokens > 0)
                sb.AppendLine($"       tokens: in={step.InputTokens}  out={step.OutputTokens}");
            if (!string.IsNullOrWhiteSpace(step.Detail))
            {
                foreach (string line in step.Detail.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    sb.AppendLine($"       {line.Trim()}");
            }
            sb.AppendLine();
        }

        // Messages
        sb.AppendLine("───────────────────────────────────────────────────────────────");
        sb.AppendLine("  AGENT MESSAGES");
        sb.AppendLine("───────────────────────────────────────────────────────────────");
        foreach (AgentMessage msg in messages)
        {
            sb.AppendLine($"  [{msg.Timestamp:HH:mm:ss}] {msg.AgentName}");
            sb.AppendLine($"  {new string('─', 61)}");
            sb.AppendLine($"  {msg.Content.Replace("\n", "\n  ")}");
            sb.AppendLine();
        }

        sb.AppendLine("═══════════════════════════════════════════════════════════════");
        sb.AppendLine("  END OF TRACE");
        sb.AppendLine("═══════════════════════════════════════════════════════════════");

        return sb.ToString();
    }
}
