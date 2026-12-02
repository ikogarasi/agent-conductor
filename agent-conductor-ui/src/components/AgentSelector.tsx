import type { AgentInfo } from '../api';

interface Props {
  agents: AgentInfo[];
  selected: string;
  onSelect: (name: string) => void;
}

const strategyBadge: Record<string, string> = {
  Sequential: 'bg-amber-50 text-amber-700 border-amber-200',
  GroupChat: 'bg-violet-50 text-violet-700 border-violet-200',
  Dynamic: 'bg-indigo-50 text-indigo-700 border-indigo-200',
};

const typeBadge: Record<string, string> = {
  MultiAgent: 'bg-blue-50 text-blue-700 border-blue-200',
  SingleAgent: 'bg-emerald-50 text-emerald-700 border-emerald-200',
};

export function AgentSelector({ agents, selected, onSelect }: Props) {
  const orchestrators = agents.filter((a) => a.type === 'MultiAgent' || a.type === 'Dynamic');
  const singleAgents = agents.filter((a) => a.type === 'SingleAgent');

  return (
    <div className="space-y-4">
      {orchestrators.length > 0 && (
        <div>
          <h3 className="text-xs font-medium text-gray-400 uppercase tracking-wider mb-2">
            Orchestrators
          </h3>
          <div className="space-y-1">
            {orchestrators.map((a) => (
              <AgentButton
                key={a.name}
                agent={a}
                isSelected={a.name === selected}
                onSelect={onSelect}
              />
            ))}
          </div>
        </div>
      )}

      {singleAgents.length > 0 && (
        <div>
          <h3 className="text-xs font-medium text-gray-400 uppercase tracking-wider mb-2">
            Single Agents
          </h3>
          <div className="space-y-1">
            {singleAgents.map((a) => (
              <AgentButton
                key={a.name}
                agent={a}
                isSelected={a.name === selected}
                onSelect={onSelect}
              />
            ))}
          </div>
        </div>
      )}
    </div>
  );
}

function AgentButton({
  agent,
  isSelected,
  onSelect,
}: {
  agent: AgentInfo;
  isSelected: boolean;
  onSelect: (name: string) => void;
}) {
  return (
    <button
      onClick={() => onSelect(agent.name)}
      className={`w-full text-left p-2.5 rounded-lg transition-all text-sm ${
        isSelected
          ? 'bg-indigo-50 border border-indigo-300 text-indigo-900'
          : 'hover:bg-gray-50 border border-transparent text-gray-700'
      }`}
    >
      <div className="font-medium truncate">{agent.name}</div>
      <div className="flex gap-1.5 mt-1.5">
        <span
          className={`text-[10px] px-1.5 py-0.5 rounded border ${typeBadge[agent.type] ?? 'bg-gray-100 text-gray-500 border-gray-200'}`}
        >
          {agent.type}
        </span>
        {agent.type === 'MultiAgent' && (
          <span
            className={`text-[10px] px-1.5 py-0.5 rounded border ${strategyBadge[agent.strategy] ?? 'bg-gray-100 text-gray-500 border-gray-200'}`}
          >
            {agent.strategy}
          </span>
        )}
      </div>
    </button>
  );
}
