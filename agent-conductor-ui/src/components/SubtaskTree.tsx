import { useEffect, useMemo, useState } from 'react';
import type { ReactNode } from 'react';
import ReactMarkdown from 'react-markdown';
import remarkGfm from 'remark-gfm';
import { fetchTask, fetchTaskLog } from '../api';
import type { DecisionLogEntry, SubtaskInfo, SubtaskStatus, TaskInfo } from '../api';

interface Props {
  taskId: string;
}

const statusStyle: Record<SubtaskStatus, { badge: string; dot: string }> = {
  Pending: { badge: 'bg-gray-100 text-gray-500 border-gray-200', dot: 'bg-gray-300' },
  Ready: { badge: 'bg-sky-50 text-sky-700 border-sky-200', dot: 'bg-sky-400' },
  Running: { badge: 'bg-amber-50 text-amber-700 border-amber-200', dot: 'bg-amber-400' },
  Succeeded: { badge: 'bg-emerald-50 text-emerald-700 border-emerald-200', dot: 'bg-emerald-500' },
  Failed: { badge: 'bg-red-50 text-red-700 border-red-200', dot: 'bg-red-500' },
  Superseded: { badge: 'bg-gray-50 text-gray-400 border-gray-200', dot: 'bg-gray-300' },
};

const taskStatusStyle: Record<string, string> = {
  Completed: 'bg-emerald-50 text-emerald-700 border-emerald-200',
  Failed: 'bg-red-50 text-red-700 border-red-200',
  Executing: 'bg-amber-50 text-amber-700 border-amber-200',
  Planning: 'bg-sky-50 text-sky-700 border-sky-200',
  Pending: 'bg-gray-100 text-gray-500 border-gray-200',
};

type LoadState =
  | { kind: 'loading' }
  | { kind: 'error'; message: string }
  | { kind: 'ready'; task: TaskInfo; log: DecisionLogEntry[] };

/**
 * Subtask tree of a Dynamic task (FR-10): subtasks grouped into dependency "waves" (everything inside one wave is
 * independent and ran in parallel), with status, agent, attempts, timing, outputs, re-planning lineage and the
 * orchestrator's decision log.
 */
export function SubtaskTree({ taskId }: Props) {
  const [state, setState] = useState<LoadState>({ kind: 'loading' });
  const [tab, setTab] = useState<'tree' | 'log'>('tree');

  useEffect(() => {
    let cancelled = false;
    Promise.all([fetchTask(taskId), fetchTaskLog(taskId)])
      .then(([task, log]) => {
        if (!cancelled) setState({ kind: 'ready', task, log });
      })
      .catch((e: unknown) => {
        if (!cancelled) setState({ kind: 'error', message: e instanceof Error ? e.message : 'Unknown error' });
      });
    return () => {
      cancelled = true;
    };
  }, [taskId]);

  if (state.kind === 'loading') {
    return <div className="p-4 text-xs text-gray-400">Loading subtask tree…</div>;
  }
  if (state.kind === 'error') {
    return <div className="p-4 text-xs text-red-600">{state.message}</div>;
  }

  const { task, log } = state;
  return (
    <div className="text-xs">
      <div className="flex items-center justify-between gap-3 px-4 py-2.5 border-b border-gray-100 bg-gray-50">
        <div className="flex items-center gap-2 min-w-0">
          <span
            className={`px-1.5 py-0.5 rounded border text-[10px] font-medium ${taskStatusStyle[task.status] ?? taskStatusStyle.Pending}`}
          >
            {task.status}
          </span>
          <span className="text-gray-500 truncate">
            {task.orchestratorName} · {task.subtasks.filter((s) => s.status !== 'Superseded').length} subtasks
          </span>
        </div>
        <div className="flex gap-1 flex-shrink-0">
          {(['tree', 'log'] as const).map((t) => (
            <button
              key={t}
              onClick={() => setTab(t)}
              className={`px-2 py-0.5 rounded text-[11px] transition-colors ${
                tab === t ? 'bg-indigo-600 text-white' : 'text-gray-500 hover:bg-gray-200'
              }`}
            >
              {t === 'tree' ? 'Subtasks' : `Decisions (${log.length})`}
            </button>
          ))}
        </div>
      </div>

      {tab === 'tree' ? <DependencyTree subtasks={task.subtasks} /> : <DecisionLog log={log} />}
    </div>
  );
}

/** Longest-path depth of every subtask; nodes with equal depth never depend on each other. */
function computeWaves(subtasks: SubtaskInfo[]): SubtaskInfo[][] {
  const byKey = new Map(subtasks.map((s) => [s.key, s]));
  const depth = new Map<string, number>();

  const visit = (s: SubtaskInfo, trail: Set<string>): number => {
    const known = depth.get(s.key);
    if (known !== undefined) return known;
    if (trail.has(s.key)) return 0; // defensive: the backend rejects cycles
    trail.add(s.key);
    let d = 0;
    for (const dep of s.dependsOn) {
      const parent = byKey.get(dep);
      if (parent) d = Math.max(d, visit(parent, trail) + 1);
    }
    trail.delete(s.key);
    depth.set(s.key, d);
    return d;
  };

  const waves: SubtaskInfo[][] = [];
  for (const s of [...subtasks].sort((a, b) => a.order - b.order)) {
    const d = visit(s, new Set());
    (waves[d] ??= []).push(s);
  }
  return waves.filter(Boolean);
}

function DependencyTree({ subtasks }: { subtasks: SubtaskInfo[] }) {
  const [showSuperseded, setShowSuperseded] = useState(false);
  const supersededCount = subtasks.filter((s) => s.status === 'Superseded').length;

  const waveOf = useMemo(() => {
    const map = new Map<string, number>();
    computeWaves(subtasks).forEach((w, i) => w.forEach((s) => map.set(s.key, i + 1)));
    return map;
  }, [subtasks]);

  const model = useMemo(() => {
    const byKey = new Map(subtasks.map((s) => [s.key, s]));
    const replacedBy = new Map<string, string[]>();
    for (const s of subtasks) {
      if (s.parentSubtask) replacedBy.set(s.parentSubtask, [...(replacedBy.get(s.parentSubtask) ?? []), s.key]);
    }
    const visible = subtasks
      .filter((s) => showSuperseded || s.status !== 'Superseded')
      .sort((a, b) => a.order - b.order);
    const visibleKeys = new Set(visible.map((s) => s.key));
    // A dependency on a superseded subtask is shown as a dependency on whatever replaced it.
    const resolve = (key: string, guard: Set<string>): string[] => {
      if (visibleKeys.has(key)) return [key];
      if (guard.has(key)) return [];
      guard.add(key);
      return (replacedBy.get(key) ?? []).flatMap((k) => resolve(k, guard));
    };
    const children = new Map<string, string[]>();
    const hasParent = new Set<string>();
    for (const s of visible) {
      const kids = [...new Set(s.dependsOn.flatMap((d) => resolve(d, new Set())))]
        .filter((k) => k !== s.key)
        .sort((x, y) => (byKey.get(x)?.order ?? 0) - (byKey.get(y)?.order ?? 0));
      children.set(s.key, kids);
      kids.forEach((k) => hasParent.add(k));
    }
    const roots = visible.filter((s) => !hasParent.has(s.key)).map((s) => s.key);
    return { byKey, replacedBy, visible, children, roots };
  }, [subtasks, showSuperseded]);

  const shown = new Set<string>();
  const renderNode = (key: string, depth: number, isLast: boolean): ReactNode => {
    const s = model.byKey.get(key);
    if (!s) return null;
    const connector =
      depth > 0 ? (
        <>
          <span
            className="absolute left-0 top-0 w-px bg-gray-300"
            style={{ height: isLast ? '1.25rem' : '100%' }}
          />
          <span className="absolute left-0 top-5 h-px w-4 bg-gray-300" />
        </>
      ) : null;
    const pad = depth > 0 ? 'pl-5' : '';

    if (shown.has(key)) {
      return (
        <li key={key} className={`relative pb-2 ${pad}`}>
          {connector}
          <div className="pt-3 text-[11px] text-gray-400 italic">
            ↗ <span className="font-mono">{key}</span> — already shown above
          </div>
        </li>
      );
    }
    shown.add(key);
    const kids = model.children.get(key) ?? [];
    return (
      <li key={key} className={`relative pb-2 ${pad}`}>
        {connector}
        <SubtaskNode
          subtask={s}
          wave={waveOf.get(key)}
          replacedBy={model.replacedBy.get(key)}
          childCount={kids.length}
        />
        {kids.length > 0 && (
          <ul className="mt-2 ml-7">{kids.map((k, i) => renderNode(k, depth + 1, i === kids.length - 1))}</ul>
        )}
      </li>
    );
  };

  const rootNodes = model.roots.map((k, i) => renderNode(k, 0, i === model.roots.length - 1));
  // Defensive: anything not reachable from a root (cycles) is still listed.
  const orphans = model.visible.filter((s) => !shown.has(s.key)).map((s) => renderNode(s.key, 0, true));

  return (
    <div className="p-4">
      <div className="mb-3 flex items-start justify-between gap-3 text-[11px] text-gray-400 leading-snug">
        <span>
          Final result at the top; each task is built from the tasks nested under it. <b className="text-gray-500">W1…Wn</b>{' '}
          is the execution wave (same wave = ran in parallel).
        </span>
        {supersededCount > 0 && (
          <button
            onClick={() => setShowSuperseded(!showSuperseded)}
            className="flex-shrink-0 px-2 py-0.5 rounded border border-gray-200 text-gray-500 hover:bg-gray-100"
          >
            {showSuperseded ? 'Hide' : 'Show'} {supersededCount} superseded
          </button>
        )}
      </div>
      <ul>
        {rootNodes}
        {orphans}
      </ul>
    </div>
  );
}

function SubtaskNode({
  subtask: s,
  wave,
  replacedBy,
  childCount,
}: {
  subtask: SubtaskInfo;
  wave?: number;
  replacedBy?: string[];
  childCount: number;
}) {
  const [open, setOpen] = useState(false);
  const style = statusStyle[s.status];
  const superseded = s.status === 'Superseded';
  const tokens = s.steps.reduce((sum, st) => sum + st.inputTokens + st.outputTokens, 0);
  const ms = s.steps.reduce((sum, st) => sum + (st.durationMs ?? 0), 0);

  return (
    <div className={`border border-gray-200 rounded-lg bg-white ${superseded ? 'opacity-60' : ''}`}>
      <button onClick={() => setOpen(!open)} className="w-full text-left px-3 py-2 flex items-start gap-2">
        <span className={`mt-1 w-2 h-2 rounded-full flex-shrink-0 ${style.dot}`} />
        <div className="min-w-0 flex-1">
          <div className="flex items-center gap-1.5">
            <span className="font-mono font-semibold text-gray-700">{s.key}</span>
            {wave !== undefined && (
              <span className="px-1 rounded bg-gray-100 text-[10px] text-gray-500 font-medium">W{wave}</span>
            )}
            <span className={`px-1.5 py-0.5 rounded border text-[10px] ${style.badge}`}>{s.status}</span>
            {s.attempt > 1 && <span className="text-amber-600 text-[10px]">attempt {s.attempt}</span>}
            {s.assignedAgentName && (
              <span className="text-indigo-600 font-medium truncate min-w-0">{s.assignedAgentName}</span>
            )}
            {s.steps.length > 0 && (
              <span className="ml-auto flex-shrink-0 tabular-nums text-[10px] text-gray-400">
                {formatMs(ms)} · {tokens} tok
              </span>
            )}
          </div>
          <p className={`mt-1 text-gray-600 leading-relaxed ${open ? '' : 'line-clamp-2'}`}>{s.description}</p>
          <div className="mt-1 flex flex-wrap gap-x-3 text-[10px] text-gray-400">
            {childCount > 0 && <span>built from {childCount}</span>}
            {s.verification.length > 0 && <span>{s.verification.length} criteria</span>}
            {s.parentSubtask && <span>replaces {s.parentSubtask}</span>}
            {replacedBy && <span>replaced by {replacedBy.join(', ')}</span>}
          </div>
        </div>
      </button>

      {open && (
        <div className="px-3 pb-3 space-y-2 border-t border-gray-100 pt-2">
          <Field label="Required capabilities" text={s.requiredCapabilities} />
          <Field label="Expected output" text={s.expectedOutput} />
          {s.outputFields.length > 0 && (
            <div>
              <div className="text-[10px] uppercase tracking-wider text-gray-400">Output fields</div>
              <div className="flex flex-wrap gap-1 mt-0.5">
                {s.outputFields.map((f) => (
                  <code key={f} className="px-1 rounded bg-indigo-50 text-indigo-600">
                    {s.key}.{f}
                  </code>
                ))}
              </div>
            </div>
          )}
          {s.verification.length > 0 && (
            <div>
              <div className="text-[10px] uppercase tracking-wider text-gray-400">Verification criteria (planner)</div>
              <ul className="mt-0.5 list-disc pl-4 text-gray-600 space-y-0.5">
                {s.verification.map((c) => (
                  <li key={c}>{c}</li>
                ))}
              </ul>
            </div>
          )}
          {s.failureReason && <Field label="Failure reason" text={s.failureReason} tone="error" />}
          {s.output && (
            <div>
              <div className="text-[10px] uppercase tracking-wider text-gray-400 mb-1">Output</div>
              <div className="p-2 rounded bg-gray-50 border border-gray-100 prose prose-sm max-w-none prose-table:text-xs max-h-72 overflow-y-auto">
                <ReactMarkdown remarkPlugins={[remarkGfm]}>{s.output}</ReactMarkdown>
              </div>
            </div>
          )}
          {s.steps.length > 0 && (
            <div>
              <div className="text-[10px] uppercase tracking-wider text-gray-400 mb-1">Execution steps</div>
              <ul className="space-y-1">
                {s.steps.map((st) => (
                  <li key={st.id} className="flex flex-wrap items-center gap-x-2 text-gray-500">
                    <span className={st.success ? 'text-emerald-600' : 'text-red-600'}>{st.success ? '✓' : '✗'}</span>
                    <span className="font-medium">{st.agentName}</span>
                    <span className="tabular-nums text-gray-400">
                      {st.durationMs !== undefined ? formatMs(st.durationMs) : '—'} · {st.inputTokens}/{st.outputTokens} tok
                    </span>
                    {st.errorMessage && <span className="text-red-500 truncate">{st.errorMessage}</span>}
                  </li>
                ))}
              </ul>
            </div>
          )}
        </div>
      )}
    </div>
  );
}

function Field({ label, text, tone }: { label: string; text: string; tone?: 'error' }) {
  if (!text) return null;
  return (
    <div>
      <div className="text-[10px] uppercase tracking-wider text-gray-400">{label}</div>
      <p className={`leading-relaxed whitespace-pre-wrap ${tone === 'error' ? 'text-red-600' : 'text-gray-600'}`}>{text}</p>
    </div>
  );
}

function DecisionLog({ log }: { log: DecisionLogEntry[] }) {
  return (
    <ol className="p-4 space-y-2">
      {log.map((l) => (
        <li key={l.id} className="flex gap-2">
          <span className="mt-1 w-1.5 h-1.5 rounded-full bg-indigo-400 flex-shrink-0" />
          <div className="min-w-0">
            <div className="flex flex-wrap items-center gap-1.5">
              <span className="font-semibold text-indigo-700">{l.decisionType}</span>
              {l.subtaskKey && <span className="font-mono text-gray-500">{l.subtaskKey}</span>}
              <span className="text-gray-300 tabular-nums">{new Date(l.timestamp).toLocaleTimeString()}</span>
            </div>
            <p className="text-gray-600 leading-relaxed">{l.rationale}</p>
          </div>
        </li>
      ))}
      {log.length === 0 && <li className="text-gray-400">No decisions were logged.</li>}
    </ol>
  );
}

function formatMs(ms: number): string {
  if (ms >= 60000) return `${(ms / 60000).toFixed(1)}m`;
  if (ms >= 1000) return `${(ms / 1000).toFixed(1)}s`;
  return `${Math.round(ms)}ms`;
}
