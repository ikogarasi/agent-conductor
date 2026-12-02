const BASE = '/api/Orchestration';

export interface AgentInfo {
  name: string;
  type: string;
  strategy: string;
  vendor: string;
  modelName: string;
  instructions: string;
  capabilities?: string;
  fallbackAgent?: string;
  scenario?: string;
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
  /** Set by the Dynamic strategy: id of the persisted task whose subtask tree can be loaded. */
  taskId?: string;
}

export type SubtaskStatus = 'Pending' | 'Ready' | 'Running' | 'Succeeded' | 'Failed' | 'Superseded';

export interface ExecutionStepInfo {
  id: string;
  agentName: string;
  success: boolean;
  errorMessage?: string;
  startedAt: string;
  finishedAt?: string;
  durationMs?: number;
  inputTokens: number;
  outputTokens: number;
  input: string;
  output?: string;
}

export interface SubtaskInfo {
  id: string;
  key: string;
  order: number;
  description: string;
  requiredCapabilities: string;
  expectedOutput: string;
  /** Named values the subtask returns as a JSON object (empty for free-form prose). */
  outputFields: string[];
  /** Pass/fail criteria the planner wrote for this subtask before it ran. */
  verification: string[];
  /** Keys of the subtasks whose output this one consumes. */
  dependsOn: string[];
  /** Key of the subtask this one replaced during re-planning. */
  parentSubtask?: string;
  status: SubtaskStatus;
  assignedAgentName?: string;
  attempt: number;
  output?: string;
  failureReason?: string;
  steps: ExecutionStepInfo[];
}

export interface TaskInfo {
  id: string;
  sessionId: string;
  orchestratorName: string;
  strategy: string;
  description: string;
  status: 'Pending' | 'Planning' | 'Executing' | 'Completed' | 'Failed';
  finalResult?: string;
  createdAt: string;
  completedAt?: string;
  subtasks: SubtaskInfo[];
}

export interface DecisionLogEntry {
  id: string;
  timestamp: string;
  decisionType: string;
  subtaskKey?: string;
  rationale: string;
  payload?: unknown;
}

export interface ScenarioInfo {
  name: string;
  agents: { name: string; strategy: string }[];
}

export interface DynamicRunDetails {
  taskStatus: string;
  subtasks: number;
  replans: number;
  agentsCreated: number;
  agentsDeduplicated: number;
  fallbackRoutings: number;
}

export interface ComparisonRun {
  agentName: string;
  strategy: string;
  success: boolean;
  error?: string;
  elapsedMs: number;
  llmCalls: number;
  inputTokens: number;
  outputTokens: number;
  totalTokens: number;
  messageCount: number;
  finalAnswer: string;
  taskId?: string;
  dynamic?: DynamicRunDetails;
}

export interface ComparisonResponse {
  message: string;
  scenario?: string;
  runs: ComparisonRun[];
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

async function getJson<T>(url: string, what: string): Promise<T> {
  const res = await fetch(url);
  if (!res.ok) throw new Error(`Failed to load ${what} (${res.status})`);
  return res.json();
}

export const fetchTask = (taskId: string) => getJson<TaskInfo>(`${BASE}/Tasks/${taskId}`, 'task');

export const fetchTaskLog = (taskId: string) =>
  getJson<DecisionLogEntry[]>(`${BASE}/Tasks/${taskId}/Log`, 'decision log');

export const fetchScenarios = () => getJson<ScenarioInfo[]>(`${BASE}/Scenarios`, 'scenarios');

export async function compareStrategies(
  message: string,
  scenario: string,
  signal?: AbortSignal,
): Promise<ComparisonResponse> {
  const res = await fetch(`${BASE}/Compare`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ message, scenario }),
    signal,
  });
  if (!res.ok) {
    const text = await res.text();
    throw new Error(`Comparison failed (${res.status}): ${text}`);
  }
  return res.json();
}
