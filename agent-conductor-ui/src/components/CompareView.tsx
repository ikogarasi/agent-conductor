import { useEffect, useRef, useState } from 'react';
import ReactMarkdown from 'react-markdown';
import remarkGfm from 'remark-gfm';
import { compareStrategies, fetchScenarios } from '../api';
import type { ComparisonResponse, ComparisonRun, ScenarioInfo } from '../api';
import { SubtaskTree } from './SubtaskTree';

const strategyBadge: Record<string, string> = {
  SingleAgent: 'bg-emerald-50 text-emerald-700 border-emerald-200',
  Sequential: 'bg-amber-50 text-amber-700 border-amber-200',
  GroupChat: 'bg-violet-50 text-violet-700 border-violet-200',
  Dynamic: 'bg-indigo-50 text-indigo-700 border-indigo-200',
};

/**
 * Strategy comparison (FR-09): one task, every orchestrator of a scenario, identical metrics side by side.
 * Runs are sequential on the server, so a comparison takes as long as all strategies together.
 */
export function CompareView() {
  const [scenarios, setScenarios] = useState<ScenarioInfo[]>([]);
  const [scenario, setScenario] = useState('');
  const [message, setMessage] = useState('');
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [result, setResult] = useState<ComparisonResponse | null>(null);
  const abortRef = useRef<AbortController | null>(null);

  useEffect(() => {
    fetchScenarios()
      .then((data) => {
        setScenarios(data);
        setScenario((current) => current || data[0]?.name || '');
      })
      .catch((e: unknown) => setError(e instanceof Error ? e.message : 'Unknown error'));
  }, []);

  useEffect(() => () => abortRef.current?.abort(), []);

  const current = scenarios.find((s) => s.name === scenario);

  const run = async () => {
    if (!scenario || !message.trim() || loading) return;
    abortRef.current?.abort();
    const controller = new AbortController();
    abortRef.current = controller;

    setLoading(true);
    setError(null);
    setResult(null);
    try {
      setResult(await compareStrategies(message.trim(), scenario, controller.signal));
    } catch (e: unknown) {
      if (!controller.signal.aborted) setError(e instanceof Error ? e.message : 'Unknown error');
    } finally {
      if (abortRef.current === controller) setLoading(false);
    }
  };

  return (
    <div className="flex-1 overflow-y-auto p-6">
      <div className="max-w-5xl mx-auto space-y-5">
        <div className="bg-white border border-gray-200 rounded-xl p-4 space-y-3">
          <div className="flex flex-wrap items-center gap-3">
            <label className="text-xs font-medium text-gray-500">Scenario</label>
            <select
              value={scenario}
              onChange={(e) => setScenario(e.target.value)}
              disabled={loading}
              className="bg-gray-50 border border-gray-200 rounded-lg px-3 py-1.5 text-sm focus:outline-none focus:ring-2 focus:ring-indigo-500"
            >
              {scenarios.map((s) => (
                <option key={s.name} value={s.name}>
                  {s.name}
                </option>
              ))}
            </select>
            {current?.agents.map((a) => (
              <span
                key={a.name}
                title={a.name}
                className={`text-[10px] px-1.5 py-0.5 rounded border ${strategyBadge[a.strategy] ?? 'bg-gray-100 text-gray-500 border-gray-200'}`}
              >
                {a.strategy}
              </span>
            ))}
          </div>

          <textarea
            value={message}
            onChange={(e) => setMessage(e.target.value)}
            disabled={loading}
            rows={3}
            placeholder="Describe the task to run under every strategy of this scenario…"
            className="w-full bg-gray-50 border border-gray-200 rounded-lg px-4 py-2.5 text-sm placeholder-gray-400 focus:outline-none focus:ring-2 focus:ring-indigo-500 disabled:opacity-50"
          />

          <div className="flex items-center justify-between">
            <p className="text-[11px] text-gray-400">
              The strategies run one after another so timings stay comparable; expect several minutes.
            </p>
            <button
              onClick={run}
              disabled={loading || !scenario || !message.trim()}
              className="px-5 py-2 bg-indigo-600 hover:bg-indigo-500 disabled:bg-gray-200 disabled:text-gray-400 text-white text-sm font-medium rounded-lg transition-colors"
            >
              {loading ? 'Running…' : `Run ${current?.agents.length ?? ''} strategies`}
            </button>
          </div>
        </div>

        {loading && (
          <div className="flex items-center gap-2 text-xs text-gray-400">
            <span className="relative flex h-2 w-2">
              <span className="animate-ping absolute inline-flex h-full w-full rounded-full bg-indigo-400 opacity-75" />
              <span className="relative inline-flex rounded-full h-2 w-2 bg-indigo-500" />
            </span>
            Running {current?.agents.map((a) => a.strategy).join(' → ')}…
          </div>
        )}

        {error && (
          <div className="p-3 rounded-lg bg-red-50 border border-red-200 text-red-700 text-sm">{error}</div>
        )}

        {result && <Results result={result} />}
      </div>
    </div>
  );
}

function Results({ result }: { result: ComparisonResponse }) {
  const ok = result.runs.filter((r) => r.success);
  const best = (pick: (r: ComparisonRun) => number) =>
    ok.length > 1 ? Math.min(...ok.map(pick)) : undefined;
  const fastest = best((r) => r.elapsedMs);
  const fewestCalls = best((r) => r.llmCalls);
  const fewestTokens = best((r) => r.totalTokens);

  return (
    <div className="space-y-4">
      <div className="bg-white border border-gray-200 rounded-xl overflow-x-auto">
        <table className="w-full text-sm">
          <thead>
            <tr className="text-left text-[11px] uppercase tracking-wider text-gray-400 border-b border-gray-100">
              <th className="px-4 py-2.5 font-medium">Strategy</th>
              <th className="px-4 py-2.5 font-medium">Outcome</th>
              <th className="px-4 py-2.5 font-medium text-right">Time</th>
              <th className="px-4 py-2.5 font-medium text-right">LLM calls</th>
              <th className="px-4 py-2.5 font-medium text-right">Tokens (in / out)</th>
              <th className="px-4 py-2.5 font-medium text-right">Messages</th>
            </tr>
          </thead>
          <tbody>
            {result.runs.map((r) => (
              <tr key={r.agentName} className="border-b border-gray-50 last:border-0">
                <td className="px-4 py-2.5">
                  <span
                    className={`text-[11px] px-1.5 py-0.5 rounded border ${strategyBadge[r.strategy] ?? 'bg-gray-100 text-gray-500 border-gray-200'}`}
                  >
                    {r.strategy}
                  </span>
                  <div className="text-[10px] text-gray-400 mt-0.5">{r.agentName}</div>
                </td>
                <td className="px-4 py-2.5">
                  {r.success ? (
                    <span className="text-emerald-600">✓ completed</span>
                  ) : (
                    <span className="text-red-600" title={r.error}>
                      ✗ {r.error ? 'error' : 'incomplete'}
                    </span>
                  )}
                </td>
                <Metric value={formatMs(r.elapsedMs)} best={r.success && r.elapsedMs === fastest} />
                <Metric value={String(r.llmCalls)} best={r.success && r.llmCalls === fewestCalls} />
                <Metric
                  value={`${r.totalTokens.toLocaleString()} (${r.inputTokens.toLocaleString()} / ${r.outputTokens.toLocaleString()})`}
                  best={r.success && r.totalTokens === fewestTokens}
                />
                <td className="px-4 py-2.5 text-right tabular-nums text-gray-500">{r.messageCount}</td>
              </tr>
            ))}
          </tbody>
        </table>
        <p className="px-4 py-2 text-[10px] text-gray-400 border-t border-gray-100">
          Highlighted = best among completed runs. LLM calls and tokens include orchestrator overhead (planner, agent
          factory, selector, aggregation); calls inside a tool-using agent turn are counted from usage metadata, so
          treat them as a lower bound.
        </p>
      </div>

      <div className="space-y-3">
        {result.runs.map((r) => (
          <RunDetails key={r.agentName} run={r} />
        ))}
      </div>
    </div>
  );
}

function Metric({ value, best }: { value: string; best: boolean }) {
  return (
    <td className={`px-4 py-2.5 text-right tabular-nums ${best ? 'text-emerald-700 font-semibold' : 'text-gray-600'}`}>
      {value}
    </td>
  );
}

function RunDetails({ run }: { run: ComparisonRun }) {
  const [open, setOpen] = useState(false);
  const [treeOpen, setTreeOpen] = useState(false);
  const d = run.dynamic;

  return (
    <div className="bg-white border border-gray-200 rounded-xl">
      <button onClick={() => setOpen(!open)} className="w-full flex items-center gap-2 px-4 py-3 text-left">
        <svg
          className={`w-3.5 h-3.5 text-gray-400 transition-transform ${open ? 'rotate-90' : ''}`}
          fill="none"
          viewBox="0 0 24 24"
          stroke="currentColor"
          strokeWidth={2}
        >
          <path strokeLinecap="round" strokeLinejoin="round" d="M9 5l7 7-7 7" />
        </svg>
        <span
          className={`text-[11px] px-1.5 py-0.5 rounded border ${strategyBadge[run.strategy] ?? 'bg-gray-100 text-gray-500 border-gray-200'}`}
        >
          {run.strategy}
        </span>
        <span className="text-sm text-gray-700 font-medium">{run.agentName}</span>
        {d && (
          <span className="text-[11px] text-gray-400">
            {d.subtasks} subtasks · {d.replans} re-plans · {d.agentsCreated} agents created
            {d.agentsDeduplicated > 0 && ` · ${d.agentsDeduplicated} deduplicated`}
            {d.fallbackRoutings > 0 && ` · ${d.fallbackRoutings} fallback`}
          </span>
        )}
      </button>

      {open && (
        <div className="border-t border-gray-100 px-4 py-3 space-y-3">
          {run.error && <p className="text-sm text-red-600">{run.error}</p>}
          {run.finalAnswer ? (
            <div className="text-sm text-gray-800 prose prose-sm max-w-none prose-table:text-xs">
              <ReactMarkdown remarkPlugins={[remarkGfm]}>{run.finalAnswer}</ReactMarkdown>
            </div>
          ) : (
            !run.error && <p className="text-sm text-gray-400">No answer was produced.</p>
          )}

          {run.taskId && (
            <div>
              <button
                onClick={() => setTreeOpen(!treeOpen)}
                className="text-[11px] text-indigo-600 hover:text-indigo-500"
              >
                {treeOpen ? 'Hide' : 'Show'} subtask tree
              </button>
              {treeOpen && (
                <div className="mt-2 border border-gray-200 rounded-xl overflow-hidden">
                  <SubtaskTree taskId={run.taskId} />
                </div>
              )}
            </div>
          )}
        </div>
      )}
    </div>
  );
}

function formatMs(ms: number): string {
  if (ms >= 60000) return `${(ms / 60000).toFixed(1)}m`;
  if (ms >= 1000) return `${(ms / 1000).toFixed(1)}s`;
  return `${Math.round(ms)}ms`;
}
