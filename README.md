# 📘 Agent Conductor

> *A platform for orchestrating multi-agent AI systems powered by large language models, supporting multiple agent interaction strategies.*

---

## 👤 Author

- **Name**: Vitalii Kutsan
- **Group**: FEIМ-12
- **Supervisor**:  Vasyl Lyashkevych, Associate Professor
- **Date**: 27.05.2026

---

## 📌 General Information

- **Project type**: Web Application (REST API + SPA)
- **Programming languages**: C#, TypeScript
- **Frameworks / Libraries**: ASP.NET Core 10, Microsoft Semantic Kernel, React 19, Vite, Tailwind CSS

---

## 🧠 Features

- 🤖 Single-agent execution with a configurable set of tools
- 🔗 Sequential orchestration: agents run one after another, each receiving the previous output
- 💬 GroupChat orchestration: an LLM dynamically selects the next agent; execution stops on a configured keyword
- 📄 YAML-driven agent configuration — all agent behavior is declared without touching the code
- 🗂️ Conversation context preserved across messages within a session
- 🔍 Step-by-step execution tracing (verbose mode)
- 📁 File generation by agents with download via API

---

## 🧱 Key Classes / Files

| Class / File | Purpose |
|-------------|---------|
| `agents-config.yaml` | Declarative definition of all agents: model, instructions, strategy, child agents |
| `Program.cs` | API entry point: service registration, CORS, routing |
| `OrchestrationController.cs` | REST controller: Invoke, Agents, Files endpoints |
| `ChatOrchestrator.cs` | Core orchestration logic for SingleAgent, Sequential, and GroupChat |
| `AiGroupChatManager.cs` | Custom GroupChat manager: LLM-based agent selection, loop detection, retry |
| `InvokeOrchestrationCommandHandler.cs` | CQRS handler: session → orchestration → files → trace |
| `YamlAgentConfigProvider.cs` | Loads and parses `agents-config.yaml` at startup |
| `KernelFactory.cs` | Builds a Semantic Kernel instance connected to the configured LLM provider |
| `AgentFactory.cs` | Creates `ChatCompletionAgent` instances with plugins and instructions |
| `InMemoryChatSessionStore.cs` | In-memory `ChatHistory` store keyed by sessionId |
| `OrchestrationTraceBuilder.cs` | Collects trace steps during orchestration |
| `App.tsx` | Root React component: agent and chat state |
| `api.ts` | HTTP client for the backend API |
| `ChatPanel` | Message display and user input component |
| `AgentSelector` | Agent list loaded from the API |
| `TracePanel` | Step-by-step trace viewer |

---

## ▶️ Getting Started

### 1. Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org/) (LTS)
- An OpenAI API key (or another supported vendor)
- *(Optional)* [Ollama](https://ollama.com/) for local models

### 2. Clone the repository

```bash
git clone https://github.com/your-user/agent-conductor.git
cd agent-conductor
```

### 3. Configure the backend

Open `AgentConductorApi/Src/AgentConductorApi/appsettings.json` and fill in the keys:

```json
{
  "AiVendors": {
    "OpenAI": {
      "ApiKey": "<your-openai-key>"
    },
    "AzureOpenAI": {
      "Endpoint": "https://<resource>.openai.azure.com/",
      "ApiKey": "<your-azure-key>"
    },
    "Ollama": {
      "Endpoint": "http://localhost:11434"
    },
    "Google": {
      "ApiKey": "<your-google-key>",
      "Endpoint": "https://generativelanguage.googleapis.com/v1beta/openai"
    }
  },
  "SerpApiSearch": {
    "ApiKey": "<your-serpapi-key>"
  },
  "AgentConfig": {
    "YamlPath": "agents-config.yaml"
  }
}
```

### 4. Run the backend

```powershell
cd AgentConductorApi\Src\AgentConductorApi
dotnet restore
dotnet run
```

API available at **http://localhost:5209**

### 5. Run the frontend

```powershell
cd agent-conductor-ui
npm install
npm run dev
```

UI available at **http://localhost:5173**  
All `/api` requests are automatically proxied to the backend.

---

## 🔌 API Examples

### 📋 Get all agents

**GET /api/Orchestration/Agents**

```json
[
  { "name": "Research_Sequential", "type": "MultiAgent", "strategy": "Sequential" },
  { "name": "Researcher_Single",   "type": "SingleAgent", "strategy": null }
]
```

---

### 🚀 Run orchestration

**POST /api/Orchestration/Invoke**

```json
{
  "agentName": "Research_GroupChat",
  "message": "Compare Qdrant, Weaviate, and Pinecone as vector databases.",
  "verbose": true
}
```

**Response:**

```json
{
  "sessionId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "messages": [
    { "agentName": "ResearcherAgent", "content": "..." },
    { "agentName": "AnalystAgent",    "content": "..." },
    { "agentName": "ReportAgent",     "content": "..." }
  ],
  "generatedFiles": ["vector_db_comparison.txt"],
  "trace": [...]
}
```

---

### 🔄 Continue a session

```json
{
  "agentName": "Research_GroupChat",
  "message": "Now add a hosting cost comparison.",
  "sessionId": "3fa85f64-5717-4562-b3fc-2c963f66afa6"
}
```

## 🖱️ User Guide

1. **Start**: open `http://localhost:5173` in your browser.

2. **Select an agent**:
   - The left panel lists all available agents.
   - On load, the first MultiAgent orchestrator is selected automatically.
   - Click an agent to see its details (model, strategy, child agents).

3. **Send a message**:
   - Type your query and press `Enter` or click the send button.
   - The response is displayed as a sequence of messages from each agent.

4. **Verbose mode**:
   - Toggle `Verbose` to see the step-by-step execution trace in the right panel.

5. **Download files**:
   - If an agent generated a file, a download link appears in the response.

6. **New session**:
   - Click `New Session` to reset the conversation context.

## 🧪 Known Issues & Solutions

| Problem | Solution |
|---------|---------|
| `401 Unauthorized` from LLM | Check the `ApiKey` in `appsettings.json` |
| Agents not showing in UI | Make sure the backend is running on port 5209 |
| Infinite loop in GroupChat | Built-in loop detection triggers after the same agent is selected 3 times in a row |
| `429 Too Many Requests` | The system retries automatically; reduce agent count if needed |
| File not found at `/Files/` | Ensure the agent invoked WriteFile and the file was saved to `output/` |

---

## 🧾 References

- [Microsoft Semantic Kernel — Documentation](https://learn.microsoft.com/en-us/semantic-kernel/overview/)
- [ASP.NET Core — Documentation](https://learn.microsoft.com/en-us/aspnet/core/)
- [OpenAI API Reference](https://platform.openai.com/docs/api-reference)
- [React — Documentation](https://react.dev/)
- [Vite — Documentation](https://vitejs.dev/)
- [YamlDotNet](https://github.com/aaubry/YamlDotNet)

---