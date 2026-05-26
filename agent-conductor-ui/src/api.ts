const BASE = '/api/Orchestration';

export interface AgentInfo {
  name: string;
  type: string;
  strategy: string;
  vendor: string;
  modelName: string;
  instructions: string;
  childAgents: string[];
  plugins: string[];
}

export interface AgentMessage {
  agentName: string;
  content: string;
  timestamp: string;
}

export interface TraceStep {
  order: number;
  eventType: string;
  agentName: string;
  detail: string;
  elapsedMs: number;
  timestamp: string;
  inputTokens: number;
  outputTokens: number;
}

export interface AgentTokenUsage {
  inputTokens: number;
  outputTokens: number;
  totalTokens: number;
}

export interface TokenUsageSummary {
  totalInputTokens: number;
  totalOutputTokens: number;
  totalTokens: number;
  perAgent: Record<string, AgentTokenUsage>;
}

export interface TraceMetrics {
  totalElapsedMs: number;
  totalSteps: number;
  agentsInvolved: number;
  perAgentMs: Record<string, number>;
  tokenUsage: TokenUsageSummary;
}

export interface OrchestrationTrace {
  orchestratorName: string;
  strategy: string;
  steps: TraceStep[];
  metrics: TraceMetrics;
}

export interface GeneratedFile {
  fileName: string;
  content: string;
  downloadUrl: string;
}

export interface OrchestrationResponse {
  sessionId: string;
  messages: AgentMessage[];
  generatedFiles?: GeneratedFile[];
  trace?: OrchestrationTrace;
}

export async function fetchAgents(): Promise<AgentInfo[]> {
  const res = await fetch(`${BASE}/Agents`);
  if (!res.ok) throw new Error(`Failed to fetch agents: ${res.status}`);
  return res.json();
}

export async function invokeOrchestration(
  agentName: string,
  message: string,
  sessionId: string | null,
  verbose: boolean,
): Promise<OrchestrationResponse> {
  const res = await fetch(`${BASE}/Invoke`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({
      agentName,
      message,
      sessionId,
      verbose,
    }),
  });
  if (!res.ok) {
    const text = await res.text();
    throw new Error(`Orchestration failed (${res.status}): ${text}`);
  }
  return res.json();
}
