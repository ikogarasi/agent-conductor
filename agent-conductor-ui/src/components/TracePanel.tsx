import { useState } from 'react';
import type { OrchestrationTrace, TraceStep } from '../api';

interface Props {
  trace: OrchestrationTrace;
}

const eventLabels: Record<string, string> = {
  orchestration_start: 'Orchestration Started',
  agent_created: 'Agent Created',
  pipeline_start: 'Pipeline Started',
  pipeline_complete: 'Pipeline Complete',
  groupchat_start: 'Group Chat Started',
  groupchat_complete: 'Group Chat Complete',
  agent_selected: 'Agent Selected',
  selection_fallback: 'Selection Fallback',
  agent_responded: 'Agent Responded',
  termination_check: 'Termination Check',
  loop_detected: 'Loop Detected',
};

const eventColors: Record<string, string> = {
  orchestration_start: 'border-blue-500 bg-blue-500',
  agent_created: 'border-cyan-500 bg-cyan-500',
  pipeline_start: 'border-amber-500 bg-amber-500',
  pipeline_complete: 'border-green-500 bg-green-500',
  groupchat_start: 'border-violet-500 bg-violet-500',
  groupchat_complete: 'border-green-500 bg-green-500',
  agent_selected: 'border-indigo-500 bg-indigo-500',
  selection_fallback: 'border-orange-500 bg-orange-500',
  agent_responded: 'border-emerald-500 bg-emerald-500',
  termination_check: 'border-rose-500 bg-rose-500',
  loop_detected: 'border-red-500 bg-red-500',
};

export function TracePanel({ trace }: Props) {
  const [expandedStep, setExpandedStep] = useState<number | null>(null);
  const tokens = trace.metrics.tokenUsage;

  return (
    <div className="p-4">
      <h2 className="text-sm font-semibold text-gray-900 mb-1">Orchestration Trace</h2>
      <p className="text-xs text-gray-400 mb-4">
        {trace.orchestratorName} · {trace.strategy}
      </p>

      {/* Metrics summary */}
      <div className="grid grid-cols-3 gap-2 mb-3">
        <MetricCard label="Total Time" value={formatMs(trace.metrics.totalElapsedMs)} />
        <MetricCard label="Steps" value={String(trace.metrics.totalSteps)} />
        <MetricCard label="Agents" value={String(trace.metrics.agentsInvolved)} />
      </div>

      {/* Token usage summary */}
      {tokens.totalTokens > 0 && (
        <div className="grid grid-cols-3 gap-2 mb-5">
          <MetricCard label="Input Tokens" value={formatNumber(tokens.totalInputTokens)} />
          <MetricCard label="Output Tokens" value={formatNumber(tokens.totalOutputTokens)} />
          <MetricCard label="Total Tokens" value={formatNumber(tokens.totalTokens)} />
        </div>
      )}

      {/* Per-agent breakdown */}
      {Object.keys(trace.metrics.perAgentMs).length > 0 && (
        <div className="mb-5">
          <h3 className="text-xs font-medium text-gray-400 uppercase tracking-wider mb-2">
            Per Agent
          </h3>
          <div className="space-y-2.5">
            {Object.entries(trace.metrics.perAgentMs)
              .sort(([, a], [, b]) => b - a)
              .map(([name, ms]) => (
                <AgentBreakdown
                  key={name}
                  name={name}
                  ms={ms}
                  totalMs={trace.metrics.totalElapsedMs}
                  tokens={tokens.perAgent[name]}
                />
              ))}
          </div>
        </div>
      )}

      {/* Step timeline */}
      <h3 className="text-xs font-medium text-gray-400 uppercase tracking-wider mb-3">
        Steps Timeline
      </h3>
      <div className="relative">
        <div className="absolute left-[7px] top-2 bottom-2 w-px bg-gray-200" />
        <div className="space-y-1">
          {trace.steps.map((step) => (
            <StepRow
              key={step.order}
              step={step}
              isExpanded={expandedStep === step.order}
              onToggle={() =>
                setExpandedStep(expandedStep === step.order ? null : step.order)
              }
            />
          ))}
        </div>
      </div>
    </div>
  );
}

function MetricCard({ label, value }: { label: string; value: string }) {
  return (
    <div className="p-2.5 rounded-lg bg-gray-50 border border-gray-200 text-center">
      <div className="text-lg font-semibold text-gray-900">{value}</div>
      <div className="text-[10px] text-gray-400 uppercase tracking-wider mt-0.5">{label}</div>
    </div>
  );
}

function AgentBreakdown({
  name,
  ms,
  totalMs,
  tokens,
}: {
  name: string;
  ms: number;
  totalMs: number;
  tokens?: { inputTokens: number; outputTokens: number; totalTokens: number };
}) {
  const pct = totalMs > 0 ? Math.round((ms / totalMs) * 100) : 0;

  return (
    <div>
      <div className="flex justify-between text-xs mb-0.5">
        <span className="text-gray-700 truncate font-medium">{name}</span>
        <span className="text-gray-400 ml-2 flex-shrink-0">
          {formatMs(ms)} ({pct}%)
        </span>
      </div>
      <div className="h-1.5 bg-gray-100 rounded-full overflow-hidden">
        <div
          className="h-full bg-indigo-500 rounded-full transition-all"
          style={{ width: `${Math.max(pct, 2)}%` }}
        />
      </div>
      {tokens && tokens.totalTokens > 0 && (
        <div className="flex gap-3 mt-1 text-[10px] text-gray-400">
          <span>{formatNumber(tokens.inputTokens)} in</span>
          <span>{formatNumber(tokens.outputTokens)} out</span>
          <span className="text-gray-500 font-medium">{formatNumber(tokens.totalTokens)} total</span>
        </div>
      )}
    </div>
  );
}

function StepRow({
  step,
  isExpanded,
  onToggle,
}: {
  step: TraceStep;
  isExpanded: boolean;
  onToggle: () => void;
}) {
  const colorClass = eventColors[step.eventType] ?? 'border-gray-400 bg-gray-400';
  const hasTokens = step.inputTokens > 0 || step.outputTokens > 0;

  return (
    <button
      onClick={onToggle}
      className="w-full text-left pl-5 relative group hover:bg-gray-50 rounded-lg transition-colors py-1.5 pr-2"
    >
      <div
        className={`absolute left-[4px] top-[11px] w-[7px] h-[7px] rounded-full border-2 ${colorClass}`}
      />

      <div className="flex items-baseline justify-between gap-2">
        <span className="text-xs font-medium text-gray-700 truncate">
          {eventLabels[step.eventType] ?? step.eventType}
          {step.agentName && (
            <span className="text-gray-400 font-normal"> · {step.agentName}</span>
          )}
        </span>
        <span className="text-[10px] text-gray-400 flex-shrink-0 tabular-nums flex items-center gap-1.5">
          {hasTokens && (
            <span className="text-gray-500">{formatNumber(step.inputTokens + step.outputTokens)}tk</span>
          )}
          {formatMs(step.elapsedMs)}
        </span>
      </div>

      {isExpanded && (
        <div className="mt-1.5 mb-1 p-2 rounded bg-gray-50 border border-gray-200 text-xs text-gray-600 leading-relaxed whitespace-pre-wrap break-words">
          {step.detail}
        </div>
      )}
    </button>
  );
}

function formatMs(ms: number): string {
  if (ms >= 60000) return `${(ms / 60000).toFixed(1)}m`;
  if (ms >= 1000) return `${(ms / 1000).toFixed(1)}s`;
  return `${Math.round(ms)}ms`;
}

function formatNumber(n: number): string {
  if (n >= 1_000_000) return `${(n / 1_000_000).toFixed(1)}M`;
  if (n >= 1_000) return `${(n / 1_000).toFixed(1)}k`;
  return String(n);
}
