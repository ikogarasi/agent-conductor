import { useState, useEffect } from 'react';
import { fetchAgents, invokeOrchestration } from './api';
import type { AgentInfo, AgentMessage, GeneratedFile, OrchestrationTrace } from './api';
import { AgentSelector } from './components/AgentSelector';
import { ChatPanel } from './components/ChatPanel';
import { AgentDetails } from './components/AgentDetails';
import { CompareView } from './components/CompareView';

export interface AgentStep {
  agentName: string;
  content: string;
  timestamp: string;
}

export type ChatEntry =
  | { type: 'user'; content: string; timestamp: string }
  | {
      type: 'orchestration';
      steps: AgentStep[];
      files: GeneratedFile[];
      trace: OrchestrationTrace | null;
      taskId: string | null;
      timestamp: string;
    };

export default function App() {
  const [agents, setAgents] = useState<AgentInfo[]>([]);
  const [selectedAgent, setSelectedAgent] = useState<string>('');
  const [sessionId, setSessionId] = useState<string | null>(null);
  const [chat, setChat] = useState<ChatEntry[]>([]);
  const [verbose, setVerbose] = useState(true);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [showDetails, setShowDetails] = useState(false);
  const [view, setView] = useState<'chat' | 'compare'>('chat');

  useEffect(() => {
    fetchAgents()
      .then((data) => {
        setAgents(data);
        const orchestrators = data.filter((a) => a.type === 'MultiAgent' || a.type === 'Dynamic');
        if (orchestrators.length > 0) setSelectedAgent(orchestrators[0].name);
        else if (data.length > 0) setSelectedAgent(data[0].name);
      })
      .catch((e) => setError(e.message));
  }, []);

  const handleSend = async (message: string) => {
    if (!selectedAgent || !message.trim()) return;

    setChat((prev) => [
      ...prev,
      { type: 'user', content: message, timestamp: new Date().toISOString() },
    ]);
    setError(null);
    setLoading(true);

    try {
      const response = await invokeOrchestration(selectedAgent, message, sessionId, verbose);
      setSessionId(response.sessionId);

      const steps: AgentStep[] = response.messages.map((m: AgentMessage) => ({
        agentName: m.agentName,
        content: m.content,
        timestamp: m.timestamp,
      }));

      setChat((prev) => [
        ...prev,
        {
          type: 'orchestration',
          steps,
          files: response.generatedFiles ?? [],
          trace: response.trace ?? null,
          taskId: response.taskId ?? null,
          timestamp: new Date().toISOString(),
        },
      ]);
    } catch (e: unknown) {
      const msg = e instanceof Error ? e.message : 'Unknown error';
      setError(msg);
    } finally {
      setLoading(false);
    }
  };

  const handleNewSession = () => {
    setSessionId(null);
    setChat([]);
    setError(null);
  };

  const currentAgentInfo = agents.find((a) => a.name === selectedAgent);

  return (
    <div className="flex h-screen bg-gray-50 text-gray-900">
      <aside className="w-72 flex-shrink-0 border-r border-gray-200 bg-white flex flex-col">
        <div className="p-4 border-b border-gray-200">
          <h1 className="text-lg font-semibold text-gray-900 tracking-tight">
            Agent Conductor
          </h1>
          <p className="text-xs text-gray-400 mt-0.5">Multi-agent orchestration platform</p>
        </div>

        <div className="p-4 flex-1 overflow-y-auto">
          <AgentSelector
            agents={agents}
            selected={selectedAgent}
            onSelect={(name) => {
              setSelectedAgent(name);
              handleNewSession();
            }}
          />

          {currentAgentInfo && (
            <button
              onClick={() => setShowDetails(!showDetails)}
              className="mt-3 w-full text-left text-xs text-indigo-600 hover:text-indigo-500 transition-colors"
            >
              {showDetails ? 'Hide' : 'Show'} agent details
            </button>
          )}

          {showDetails && currentAgentInfo && (
            <AgentDetails agent={currentAgentInfo} allAgents={agents} />
          )}
        </div>

        <div className="p-4 border-t border-gray-200 space-y-3">
          <label className="flex items-center gap-2 text-sm cursor-pointer">
            <input
              type="checkbox"
              checked={verbose}
              onChange={(e) => setVerbose(e.target.checked)}
              className="rounded border-gray-300 bg-white text-indigo-600 focus:ring-indigo-500 focus:ring-offset-0"
            />
            <span className="text-gray-600">Verbose trace</span>
          </label>

          {sessionId && (
            <div className="text-xs text-gray-400 truncate" title={sessionId}>
              Session: {sessionId.slice(0, 12)}...
            </div>
          )}

          <button
            onClick={handleNewSession}
            className="w-full text-sm py-1.5 px-3 rounded-md bg-gray-100 hover:bg-gray-200 text-gray-700 transition-colors border border-gray-200"
          >
            New Session
          </button>
        </div>
      </aside>

      <main className="flex-1 flex flex-col min-w-0">
        <div className="flex gap-1 px-6 pt-3 border-b border-gray-200 bg-white">
          {(['chat', 'compare'] as const).map((v) => (
            <button
              key={v}
              onClick={() => setView(v)}
              className={`px-3 py-2 text-sm -mb-px border-b-2 transition-colors ${
                view === v
                  ? 'border-indigo-600 text-indigo-600 font-medium'
                  : 'border-transparent text-gray-500 hover:text-gray-700'
              }`}
            >
              {v === 'chat' ? 'Chat' : 'Compare strategies'}
            </button>
          ))}
        </div>

        {view === 'chat' ? (
          <ChatPanel
            chat={chat}
            loading={loading}
            error={error}
            onSend={handleSend}
          />
        ) : (
          <CompareView />
        )}
      </main>
    </div>
  );
}
