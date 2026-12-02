import { useRef, useEffect, useState } from 'react';
import ReactMarkdown from 'react-markdown';
import remarkGfm from 'remark-gfm';
import type { ChatEntry, AgentStep } from '../App';
import type { GeneratedFile, OrchestrationTrace } from '../api';
import { TracePanel } from './TracePanel';
import { SubtaskTree } from './SubtaskTree';

interface Props {
  chat: ChatEntry[];
  loading: boolean;
  error: string | null;
  onSend: (message: string) => void;
}

const agentColorMap: Record<string, { dot: string; text: string; border: string }> = {};
const palette = [
  { dot: 'bg-sky-500', text: 'text-sky-700', border: 'border-sky-200' },
  { dot: 'bg-emerald-500', text: 'text-emerald-700', border: 'border-emerald-200' },
  { dot: 'bg-amber-500', text: 'text-amber-700', border: 'border-amber-200' },
  { dot: 'bg-violet-500', text: 'text-violet-700', border: 'border-violet-200' },
  { dot: 'bg-rose-500', text: 'text-rose-700', border: 'border-rose-200' },
  { dot: 'bg-cyan-500', text: 'text-cyan-700', border: 'border-cyan-200' },
];

function getAgentColor(name: string) {
  if (!agentColorMap[name]) {
    agentColorMap[name] = palette[Object.keys(agentColorMap).length % palette.length];
  }
  return agentColorMap[name];
}

export function ChatPanel({ chat, loading, error, onSend }: Props) {
  const [input, setInput] = useState('');
  const bottomRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    bottomRef.current?.scrollIntoView({ behavior: 'smooth' });
  }, [chat, loading]);

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    if (!input.trim() || loading) return;
    onSend(input.trim());
    setInput('');
  };

  return (
    <>
      <div className="flex-1 overflow-y-auto p-6 space-y-5">
        {chat.length === 0 && !loading && (
          <div className="flex items-center justify-center h-full">
            <div className="text-center text-gray-400">
              <div className="text-4xl mb-3">🎼</div>
              <p className="text-lg font-medium text-gray-500">Agent Conductor</p>
              <p className="text-sm mt-1">Select an orchestrator and send a message to begin</p>
            </div>
          </div>
        )}

        {chat.map((entry, i) =>
          entry.type === 'user' ? (
            <UserBubble key={i} content={entry.content} />
          ) : (
            <OrchestrationBlock key={i} steps={entry.steps} files={entry.files} trace={entry.trace} taskId={entry.taskId} />
          ),
        )}

        {loading && <ThinkingIndicator />}

        {error && (
          <div className="max-w-2xl mx-auto p-3 rounded-lg bg-red-50 border border-red-200 text-red-700 text-sm">
            {error}
          </div>
        )}

        <div ref={bottomRef} />
      </div>

      <form onSubmit={handleSubmit} className="border-t border-gray-200 p-4 bg-white">
        <div className="flex gap-3 max-w-3xl mx-auto">
          <input
            type="text"
            value={input}
            onChange={(e) => setInput(e.target.value)}
            placeholder="Type your message..."
            disabled={loading}
            className="flex-1 bg-gray-50 border border-gray-200 rounded-lg px-4 py-2.5 text-sm text-gray-900 placeholder-gray-400 focus:outline-none focus:ring-2 focus:ring-indigo-500 focus:border-transparent disabled:opacity-50 transition-all"
          />
          <button
            type="submit"
            disabled={loading || !input.trim()}
            className="px-5 py-2.5 bg-indigo-600 hover:bg-indigo-500 disabled:bg-gray-200 disabled:text-gray-400 text-white text-sm font-medium rounded-lg transition-colors"
          >
            Send
          </button>
        </div>
      </form>
    </>
  );
}

function UserBubble({ content }: { content: string }) {
  return (
    <div className="flex justify-end">
      <div className="max-w-[65%] bg-indigo-600 text-white rounded-2xl rounded-br-md px-4 py-3">
        <div className="text-sm leading-relaxed whitespace-pre-wrap">{content}</div>
      </div>
    </div>
  );
}

function OrchestrationBlock({
  steps,
  files,
  trace,
  taskId,
}: {
  steps: AgentStep[];
  files: GeneratedFile[];
  trace: OrchestrationTrace | null;
  taskId: string | null;
}) {
  const [expanded, setExpanded] = useState(false);
  const [traceOpen, setTraceOpen] = useState(false);
  const [treeOpen, setTreeOpen] = useState(false);

  const hasThinking = steps.length > 1;
  const thinkingSteps = hasThinking ? steps.slice(0, -1) : [];
  const finalStep = steps[steps.length - 1];

  return (
    <div className="max-w-3xl space-y-2">
      {/* Thinking process (intermediate agents) */}
      {hasThinking && (
        <button
          onClick={() => setExpanded(!expanded)}
          className="flex items-center gap-2 text-xs text-gray-400 hover:text-gray-600 transition-colors group"
        >
          <svg
            className={`w-3.5 h-3.5 transition-transform ${expanded ? 'rotate-90' : ''}`}
            fill="none"
            viewBox="0 0 24 24"
            stroke="currentColor"
            strokeWidth={2}
          >
            <path strokeLinecap="round" strokeLinejoin="round" d="M9 5l7 7-7 7" />
          </svg>
          <span className="flex items-center gap-1.5">
            <span className="relative flex h-2 w-2">
              <span className="absolute inline-flex h-full w-full rounded-full bg-amber-300 opacity-40" />
              <span className="relative inline-flex rounded-full h-2 w-2 bg-amber-400" />
            </span>
            Thought for {thinkingSteps.length} step{thinkingSteps.length > 1 ? 's' : ''}
            <span className="text-gray-300">·</span>
            {thinkingSteps.map((s) => s.agentName).filter(Boolean).join(' → ')}
          </span>
        </button>
      )}

      {expanded && (
        <div className="ml-1.5 border-l-2 border-gray-200 pl-4 space-y-3 py-1">
          {thinkingSteps.map((step, i) => (
            <ThinkingStep key={i} step={step} index={i + 1} total={thinkingSteps.length} />
          ))}
        </div>
      )}

      {/* Final answer */}
      {finalStep && (
        <div className="bg-white border border-gray-200 rounded-xl shadow-sm">
          {finalStep.agentName && (
            <div className="px-4 pt-3 pb-0 flex items-center gap-2">
              <span
                className={`w-2 h-2 rounded-full ${getAgentColor(finalStep.agentName).dot}`}
              />
              <span className={`text-xs font-semibold ${getAgentColor(finalStep.agentName).text}`}>
                {finalStep.agentName}
              </span>
              {hasThinking && (
                <span className="text-[10px] text-gray-300 font-normal">final answer</span>
              )}
            </div>
          )}
          <div className="px-4 py-3 text-sm leading-relaxed text-gray-800 prose prose-sm max-w-none prose-table:text-xs prose-pre:bg-gray-50 prose-pre:text-gray-700 prose-code:text-indigo-600 prose-code:bg-indigo-50 prose-code:px-1 prose-code:rounded prose-headings:text-gray-900">
            <ReactMarkdown remarkPlugins={[remarkGfm]}>{finalStep.content}</ReactMarkdown>
          </div>

          {/* Generated files */}
          {files.length > 0 && (
            <div className="px-4 pb-3 pt-0 space-y-2">
              {files.map((file) => (
                <FileAttachment key={file.fileName} file={file} />
              ))}
            </div>
          )}
        </div>
      )}

      {/* Subtask tree (Dynamic strategy) */}
      {taskId && (
        <div>
          <button
            onClick={() => setTreeOpen(!treeOpen)}
            className="flex items-center gap-1.5 text-[11px] text-indigo-500 hover:text-indigo-600 transition-colors mt-1"
          >
            <svg
              className={`w-3 h-3 transition-transform ${treeOpen ? 'rotate-90' : ''}`}
              fill="none"
              viewBox="0 0 24 24"
              stroke="currentColor"
              strokeWidth={2}
            >
              <path strokeLinecap="round" strokeLinejoin="round" d="M9 5l7 7-7 7" />
            </svg>
            {treeOpen ? 'Hide' : 'Show'} subtask tree
          </button>

          {treeOpen && (
            <div className="mt-2 border border-gray-200 rounded-xl bg-white overflow-hidden">
              <SubtaskTree taskId={taskId} />
            </div>
          )}
        </div>
      )}

      {/* Trace toggle */}
      {trace && (
        <div>
          <button
            onClick={() => setTraceOpen(!traceOpen)}
            className="flex items-center gap-1.5 text-[11px] text-gray-400 hover:text-gray-500 transition-colors mt-1"
          >
            <svg
              className={`w-3 h-3 transition-transform ${traceOpen ? 'rotate-90' : ''}`}
              fill="none"
              viewBox="0 0 24 24"
              stroke="currentColor"
              strokeWidth={2}
            >
              <path strokeLinecap="round" strokeLinejoin="round" d="M9 5l7 7-7 7" />
            </svg>
            {traceOpen ? 'Hide' : 'Show'} trace
            <span className="text-gray-300">·</span>
            <span className="tabular-nums">{formatMs(trace.metrics.totalElapsedMs)}</span>
            <span className="text-gray-300">·</span>
            {trace.metrics.totalSteps} steps
          </button>

          {traceOpen && (
            <div className="mt-2 border border-gray-200 rounded-xl bg-white overflow-hidden">
              <TracePanel trace={trace} />
            </div>
          )}
        </div>
      )}
    </div>
  );
}

function FileAttachment({ file }: { file: GeneratedFile }) {
  const [previewOpen, setPreviewOpen] = useState(false);

  return (
    <div className="border border-gray-200 rounded-lg bg-gray-50 overflow-hidden">
      <div className="flex items-center justify-between px-3 py-2">
        <button
          onClick={() => setPreviewOpen(!previewOpen)}
          className="flex items-center gap-2 text-xs text-gray-700 hover:text-gray-900 transition-colors min-w-0"
        >
          <svg className="w-4 h-4 text-gray-400 flex-shrink-0" fill="none" viewBox="0 0 24 24" stroke="currentColor" strokeWidth={1.5}>
            <path strokeLinecap="round" strokeLinejoin="round" d="M19.5 14.25v-2.625a3.375 3.375 0 00-3.375-3.375h-1.5A1.125 1.125 0 0113.5 7.125v-1.5a3.375 3.375 0 00-3.375-3.375H8.25m2.25 0H5.625c-.621 0-1.125.504-1.125 1.125v17.25c0 .621.504 1.125 1.125 1.125h12.75c.621 0 1.125-.504 1.125-1.125V11.25a9 9 0 00-9-9z" />
          </svg>
          <span className="font-medium truncate">{file.fileName}</span>
          <svg
            className={`w-3 h-3 text-gray-400 transition-transform flex-shrink-0 ${previewOpen ? 'rotate-90' : ''}`}
            fill="none"
            viewBox="0 0 24 24"
            stroke="currentColor"
            strokeWidth={2}
          >
            <path strokeLinecap="round" strokeLinejoin="round" d="M9 5l7 7-7 7" />
          </svg>
        </button>
        <a
          href={file.downloadUrl}
          download={file.fileName}
          className="flex items-center gap-1 text-[11px] text-indigo-600 hover:text-indigo-500 font-medium flex-shrink-0 ml-2"
        >
          <svg className="w-3.5 h-3.5" fill="none" viewBox="0 0 24 24" stroke="currentColor" strokeWidth={2}>
            <path strokeLinecap="round" strokeLinejoin="round" d="M3 16.5v2.25A2.25 2.25 0 005.25 21h13.5A2.25 2.25 0 0021 18.75V16.5M16.5 12L12 16.5m0 0L7.5 12m4.5 4.5V3" />
          </svg>
          Download
        </a>
      </div>
      {previewOpen && (
        <div className="border-t border-gray-200 px-3 py-2 max-h-64 overflow-y-auto">
          <pre className="text-xs text-gray-600 whitespace-pre-wrap font-mono leading-relaxed">
            {file.content}
          </pre>
        </div>
      )}
    </div>
  );
}

function ThinkingStep({
  step,
  index,
  total,
}: {
  step: AgentStep;
  index: number;
  total: number;
}) {
  const [open, setOpen] = useState(false);
  const color = getAgentColor(step.agentName || 'unknown');
  const preview =
    step.content.length > 120 ? step.content.slice(0, 120) + '...' : step.content;

  return (
    <div className="text-xs">
      <button
        onClick={() => setOpen(!open)}
        className="flex items-start gap-2 text-left w-full group"
      >
        <span className={`mt-1 w-1.5 h-1.5 rounded-full flex-shrink-0 ${color.dot}`} />
        <div className="min-w-0">
          <div className="flex items-center gap-1.5">
            <span className={`font-semibold ${color.text}`}>{step.agentName}</span>
            <span className="text-gray-300">
              step {index}/{total}
            </span>
          </div>
          {!open && (
            <p className="text-gray-400 mt-0.5 leading-relaxed truncate">{preview}</p>
          )}
        </div>
      </button>
      {open && (
        <div className="mt-1.5 ml-3.5 p-2.5 rounded-lg bg-gray-50 border border-gray-100 text-gray-600 leading-relaxed prose prose-sm max-w-none prose-table:text-xs prose-code:text-indigo-600 prose-code:bg-indigo-50 prose-code:px-1 prose-code:rounded">
          <ReactMarkdown remarkPlugins={[remarkGfm]}>{step.content}</ReactMarkdown>
        </div>
      )}
    </div>
  );
}

function ThinkingIndicator() {
  return (
    <div className="max-w-3xl">
      <div className="flex items-center gap-2 text-xs text-gray-400">
        <span className="relative flex h-2 w-2">
          <span className="animate-ping absolute inline-flex h-full w-full rounded-full bg-indigo-400 opacity-75" />
          <span className="relative inline-flex rounded-full h-2 w-2 bg-indigo-500" />
        </span>
        <span>Thinking...</span>
      </div>
      <div className="mt-2 ml-1.5 border-l-2 border-gray-200 pl-4 py-2 space-y-2">
        {[1, 2, 3].map((i) => (
          <div
            key={i}
            className="h-3 rounded bg-gray-100 animate-pulse"
            style={{ width: `${60 + i * 10}%`, animationDelay: `${i * 200}ms` }}
          />
        ))}
      </div>
    </div>
  );
}

function formatMs(ms: number): string {
  if (ms >= 60000) return `${(ms / 60000).toFixed(1)}m`;
  if (ms >= 1000) return `${(ms / 1000).toFixed(1)}s`;
  return `${Math.round(ms)}ms`;
}
