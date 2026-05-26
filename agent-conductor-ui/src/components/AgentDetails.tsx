import type { AgentInfo } from '../api';

interface Props {
  agent: AgentInfo;
  allAgents: AgentInfo[];
}

export function AgentDetails({ agent, allAgents }: Props) {
  const childInfos = agent.childAgents
    .map((name) => allAgents.find((a) => a.name === name))
    .filter(Boolean) as AgentInfo[];

  return (
    <div className="mt-3 p-3 rounded-lg bg-gray-50 border border-gray-200 text-xs space-y-3">
      <div>
        <span className="text-gray-400">Model:</span>{' '}
        <span className="text-gray-700">
          {agent.vendor}/{agent.modelName}
        </span>
      </div>
      <div>
        <span className="text-gray-400">Instructions:</span>
        <p className="text-gray-600 mt-1 leading-relaxed">{agent.instructions}</p>
      </div>
      {agent.plugins.length > 0 && (
        <div>
          <span className="text-gray-400">Plugins:</span>
          <div className="flex flex-wrap gap-1 mt-1">
            {agent.plugins.map((p) => (
              <span
                key={p}
                className="px-1.5 py-0.5 rounded bg-white text-gray-700 border border-gray-200"
              >
                {p}
              </span>
            ))}
          </div>
        </div>
      )}
      {childInfos.length > 0 && (
        <div>
          <span className="text-gray-400">Child Agents:</span>
          <div className="mt-1 space-y-2">
            {childInfos.map((child) => (
              <div
                key={child.name}
                className="p-2 rounded bg-white border border-gray-200"
              >
                <div className="font-medium text-gray-700">{child.name}</div>
                <div className="text-gray-400 mt-0.5">
                  {child.vendor}/{child.modelName}
                </div>
                {child.plugins.length > 0 && (
                  <div className="flex gap-1 mt-1">
                    {child.plugins.map((p) => (
                      <span
                        key={p}
                        className="px-1 py-0.5 rounded bg-gray-50 text-gray-500 text-[10px] border border-gray-100"
                      >
                        {p}
                      </span>
                    ))}
                  </div>
                )}
              </div>
            ))}
          </div>
        </div>
      )}
    </div>
  );
}
