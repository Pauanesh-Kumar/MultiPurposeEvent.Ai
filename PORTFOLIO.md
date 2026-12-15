# MultiPurposeEvent.Ai: Portfolio Guide

## 1. Definition
MultiPurposeEvent.Ai is one consolidated solution: an AI (Artificial Intelligence) microservice for an events platform.
It combines a chat bot, an analysis app, AI agents, ML.NET (Machine Learning .NET), Semantic Kernel and MCP (Model Context Protocol),
and it can be reused by any other project as a REST (Representational State Transfer) API, a NuGet client library, or an MCP server.

## 2. Problem
- Organisers cannot read hundreds of feedback messages; attendees cannot find event facts quickly.
- A plain LLM (Large Language Model) does not know your data and can invent answers.
- AI demos are often one-off scripts: not secure, not tested, not reusable by other projects.
- A portfolio must prove skills: AI logic, architecture, security, testing and delivery, not only "it calls an API".

## 3. Task (requested skills and where each one is proven)

| Requested skill | Status | Where |
|---|---|---|
| Chat API | Implemented; live provider verification needed | `POST /api/ask`, `/api/agent/chat`; `client/FeedbackChat.tsx` is an example |
| Analysis | Implemented; integrated flow needs end-to-end verification | sentiment, `FeedbackAnalytics`, `/report`, Angular author summary; `client/AnalysisPanel.tsx` is an example |
| RAG (Retrieval-Augmented Generation) | Implemented; live provider verification needed | `RagService`, pgvector store, ingestion |
| AI agent with tools | Implemented; live provider verification needed | `AgentChatHandler`, `EventAgentTools` |
| Agentic AI (multi-step, tool loop, memory) | Prototype | Microsoft.Extensions.AI tool loop capped at 6; PostgreSQL `IConversationStore` |
| ML.NET | Done (2 models) | recommender (matrix factorization) and local sentiment classifier |
| Semantic Kernel | Added | `SemanticKernelAssistant`, `SkEventPlugin`, `POST /api/agent/sk-chat` |
| MCP server | Added | `MultiPurposeEvent.Mcp` (5 read-only tools, stdio and HTTP) |
| MCP client (use other servers wisely) | Added | `McpToolProvider` with allowlist |
| Reusable as API or microservice | Added | API key auth, health checks, Docker, compose, typed client, CI |
| Tests | Added | `tests/MultiPurposeEvent.Tests` (fake `IChatClient`) |

## 4. Explanation (how the pieces fit, and why)

| Piece | Why it exists |
|---|---|
| Clean Architecture | Business logic does not depend on any AI vendor, so models can be swapped |
| Mediator (MediatR) | One feature = one request + one handler; REST, MCP and agents all reuse the same handlers (DRY) |
| Microsoft.Extensions.AI **and** Semantic Kernel | Two engines behind one task so you can compare them and explain the trade-offs |
| ML.NET beside the LLM | Numbers and cheap classification belong to classic ML; the LLM writes language |
| "LLM labels, ML.NET learns" | Feedback analysed by the LLM becomes training data for a free local model |
| MCP server | Any MCP-aware client (Claude, VS Code) can use the service without custom code |
| MCP allowlist and read-only tools | External tools and descriptions are untrusted; deny by default |
| Typed client + Docker + CI | Other projects consume it as a normal dependency or container |

## 5. Solution (consolidated architecture)

```mermaid
flowchart LR
    Angular["Angular UI"] --> Main["Main API: Application, Domain, Infrastructure"]
    Main --> SQL[("SQL Server")]
    Main --> Rec["Main API ML.NET poetry recommendations"]
    Rec --> SQL
    Main -->|"service key"| API["AI REST API"]
    Client["Other .NET apps / typed client"] --> API
    API --> Handlers["Application: MediatR handlers and ports"]
    MCPClient["MCP client"] --> MCP["Independent MCP server"]
    MCP --> Handlers
    Handlers --> Infra["AI Infrastructure adapters"]
    Infra --> PG[("PostgreSQL / pgvector")]
    Infra --> Provider["Local Ollama or configured provider"]
    Infra --> ML["AI ML.NET models"]
```

The main API recommendation model is separate from the AI service's event and sentiment models. React components are examples, not the Angular application.

## 6. Use case (demo script)

### Integrated creativity demo

Chat sentiment preserves readable Unicode in JSON-framed model prompts. Local checks covered one positive, one negative and one neutral Hindi example; these examples do not establish overall accuracy.

1. Open Angular `/questions`; ask a non-sensitive question and inspect the answer and linked public sources. The main API supplies recent public works; the AI API uses embeddings, temporary pgvector retrieval and a chat model. Answers and references still require human review.
2. Sign in as an author and request writing review from the create or edit screen. Suggestions are not applied automatically; private draft text is sent to the configured provider.
3. Open an owned creativity summary and inspect reactions and sentiment. ML.NET mode requires a trained model; chat mode sends comments to the provider. Show unavailable and untrained states honestly.
4. View poetry recommendations in the public feed. This is the main API's separate content-based ML.NET model, not the AI service's event recommender.

The browser calls the main API, not the AI service with its secret key. `/messages` is user-to-user messaging, not an AI chat. See [architecture and evidence](docs/ARCHITECTURE.md) and [setup](docs/MULTIPURPOSE-INTEGRATION.md). Verify the live provider and SQL Server in the target environment before presenting a live result.

### Standalone AI API demo
1. Follow `docs/LOCAL-RUN.md` to configure the API, migrate the database and seed the sample event. Configure valid Azure OpenAI deployments before making AI calls.
2. Ingest the sample event through the admin endpoint, then submit feedback and show sentiment, topics and summary.
3. Use the statistics and report endpoints; `client/AnalysisPanel.tsx` is an example, not a standalone application.
4. Ask "Where is parking?" and inspect the cited RAG answer; verify how the service handles an unknown question.
5. Ask the agent a two-step question; show `toolsUsed`; repeat on `/sk-chat` and compare.
6. Once at least 30 analysed feedback rows are available, train the local sentiment model, compare its accuracy against the baseline and call `/api/ml/sentiment`.
7. With the MCP server separately configured, use an MCP client to search events; see `docs/MCP-GUIDE.md`.

## 7. Code example (a consuming project)

```csharp
// Program.cs of ANY other .NET project
builder.Services.AddMpeAiClient(o =>
{
    o.BaseAddress = new Uri("https://ai.example.com");
    o.ApiKey = builder.Configuration["MpeAi:ApiKey"];
});

// anywhere
var result = await ai.SubmitFeedbackAsync(eventId, "Great speakers, parking was hard.");
Console.WriteLine($"{result.Sentiment}: {result.Summary}");
```

## 8. Interview questions (STAR method: Situation, Task, Action, Result)

**Q1. Tell me about a time you made an AI feature reliable.**
- **Situation:** Feedback analysis returned free text, so parsing failed randomly.
- **Task:** Make the result predictable and safe to store.
- **Action:** Used structured output into a typed record, rejected malformed analyses, wrapped input in tags, and added handler tests with a fake `IChatClient`.
- **Result:** Invalid analyses are not stored as training labels; unit tests exercise the handler without network calls. Tags alone do not prevent prompt injection.

**Q2. How did you control AI cost?**
- **Situation:** Every sentiment check and every report called the LLM.
- **Task:** Cut cost without losing quality.
- **Action:** Code computes counts and averages; the LLM only writes the narrative from 40 short summaries; a local ML.NET model classifies sentiment for free; rate limits and a capped tool loop.
- **Result:** Counts are computed without an LLM. The sentiment trainer reports accuracy against a majority-class baseline; real-world accuracy and costs still need evaluation.

**Q3. How did you use MCP safely?**
- **Situation:** The agent could gain tools from outside servers, and a tool description can carry a prompt injection.
- **Task:** Use MCP without handing control to unknown servers.
- **Action:** Server side: 5 read-only tools, no admin or write tools, API key, input limits. Client side: deny by default, per-server allowlist of tool names, timeouts, only trusted servers.
- **Result:** The exposed MCP tools are read-only, but deployment still requires gateway rate limits, authorization and security testing.

**Q4. Why two agent engines?**
- **Situation:** Teams ask whether to choose Semantic Kernel or Microsoft.Extensions.AI.
- **Task:** Give evidence, not opinion.
- **Action:** Implemented the same tools once (`EventAgentTools`) and plugged both engines in behind one task.
- **Result:** Both engines reuse local tools through adapters. They are not equivalent: only the Microsoft.Extensions.AI path adds configured external MCP tools and applies the six-iteration cap.
