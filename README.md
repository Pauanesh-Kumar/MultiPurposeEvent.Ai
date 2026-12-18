# MultiPurposeEvent.Ai

One consolidated AI (Artificial Intelligence) solution for the MultiPurposeEvent application, built with .NET 11, C# 15,
Clean Architecture, the Mediator pattern, EF Core (Entity Framework Core), PostgreSQL + pgvector, ML.NET, Semantic Kernel and MCP (Model Context Protocol).
It can run as a REST (Representational State Transfer) API, as an MCP server, or be used from any .NET project through a typed client.

## Documentation map

New to the system? Read these in order:

1. [Architecture](docs/ARCHITECTURE.md): the three applications, databases, security boundaries and request flow.
2. [Developer guide](docs/DEVELOPER-GUIDE.md): project structure, configuration map and where to find each feature in code.
3. [Integration and local setup](docs/MULTIPURPOSE-INTEGRATION.md): configure and run Angular, the main API and the AI service together.
4. [Testing and results](docs/TESTING-AND-RESULTS.md): automated tests, expected outputs, observed results and troubleshooting.
5. [AI engineering and interview guide](docs/AI-ENGINEERING-INTERVIEW-GUIDE.md): application-specific AI concepts, architecture, examples, operations and interview preparation. Also available as a [Google Docs-compatible DOCX](docs/AI-ENGINEERING-INTERVIEW-GUIDE.docx).
6. [Portfolio demo](PORTFOLIO.md): a walkthrough and talking points. For the AI API alone use [local run](docs/LOCAL-RUN.md); for MCP use [MCP guide](docs/MCP-GUIDE.md).

The main API and Angular UI are separate repositories; links and configuration roles are listed in the developer guide.

## Portfolio snapshot

**Problem:** creative authors need useful feedback, readers need help discovering public works, and event organizers need context-aware analysis.

**Approach:** the Angular application calls the main .NET API, which owns users and SQL Server data. It calls this separate AI API server-to-server for author sentiment, writing review and public question answering. The AI API also provides independent event RAG, agents and recommendations. The main API has a separate local poetry recommendation model.

```mermaid
flowchart LR
    UI["Angular UI"] -->|"HTTP / JWT"| Main["Main API - .NET 10<br/>controllers, Application, Domain, Infrastructure"]
    Main --> SQL[("SQL Server: creativity, media, messages")]
    Main --> Rec["Main API ML.NET<br/>public-poetry recommendations"]
    Rec -->|"public corpus and reactions"| SQL
    Main -->|"service key: Q&A, writing, sentiment"| AI["AI API - .NET 11"]
    AI --> PG[("PostgreSQL / pgvector<br/>AI data and temporary search")]
    AI --> Provider["Local Ollama or configured chat and embedding provider"]
    AI --> Models["AI ML.NET sentiment and event recommender"]
```

The main API recommendation model is separate from the AI service's models; the browser never receives the AI service key.

[Architecture](docs/ARCHITECTURE.md) | [Developer guide](docs/DEVELOPER-GUIDE.md) | [Integration](docs/MULTIPURPOSE-INTEGRATION.md) | [Tests and outputs](docs/TESTING-AND-RESULTS.md) | [Portfolio demo](PORTFOLIO.md) | [Main API](https://github.com/Pauanesh-Kumar/MultiPurposeEventSolution) | [Angular UI](https://github.com/Pauanesh-Kumar/Pauanesh-Kumar-MultiPurposeEvent-UI)

This is a portfolio prototype, not a production-readiness claim. Live provider and multi-service verification, security hardening, backup/recovery and load testing remain deployment responsibilities.

## Projects

| Project | Role |
|---|---|
| `src/MultiPurposeEvent.Domain` | Entities only |
| `src/MultiPurposeEvent.Application` | Mediator handlers, ports, prompts, agent tools (no vendor code) |
| `src/MultiPurposeEvent.Infrastructure` | Azure OpenAI, Semantic Kernel, EF Core + pgvector, ML.NET models, MCP client |
| `src/MultiPurposeEvent.Api` | REST endpoints, API-key auth, rate limit, error handling |
| `src/MultiPurposeEvent.Mcp` | MCP server (5 read-only tools; stdio and HTTP) |
| `src/MultiPurposeEvent.Ai.Client` | Typed client (NuGet-ready) for other projects |
| `tests/MultiPurposeEvent.Tests` | Unit tests with a fake `IChatClient` |
| `client/` | React: `FeedbackChat.tsx`, `AnalysisPanel.tsx` |

## Capabilities

| Capability | Technology | Endpoint |
|---|---|---|
| Feedback sentiment + summary | LLM (Large Language Model), structured output | `POST /api/feedback` |
| Statistics | Plain code | `GET /api/events/{id}/feedback/summary` |
| Organiser report | Code counts, LLM writes | `POST /api/events/{id}/report` |
| Q&A with citations | RAG (Retrieval-Augmented Generation) | `POST /api/ask`, `/api/ask/stream` |
| Agent, engine 1 | Microsoft.Extensions.AI tools | `POST /api/agent/chat` |
| Agent, engine 2 | Semantic Kernel plugins | `POST /api/agent/sk-chat` |
| Local or chat sentiment | ML.NET classifier or chat model | `POST /api/ml/sentiment`, `/api/sentiment/chat` |
| Writing review | Chat model | `POST /api/writing/review` |
| Public creativity questions | Temporary pgvector retrieval + chat model | `POST /api/questions/answer` |
| Event recommendations | ML.NET matrix factorization | `GET /api/users/{id}/recommendations` |
| Admin | ingest, train (two models) | `POST /api/admin/...` |
| MCP tools | ModelContextProtocol SDK | `/mcp` or `--stdio` |

## Run it (PowerShell)

For the tested Windows walkthrough, including database setup on port 15439, sample requests, troubleshooting and shutdown, see [docs/LOCAL-RUN.md](docs/LOCAL-RUN.md). That guide avoids conflicts with an existing PostgreSQL service on port 5432. For the existing Angular and main API creativity-sentiment integration, follow [docs/MULTIPURPOSE-INTEGRATION.md](docs/MULTIPURPOSE-INTEGRATION.md).

When launched from Visual Studio, the Development root page links to health and OpenAPI. This project is an API, not a complete chat website; the React files are examples. Use `src\MultiPurposeEvent.Api\requests.http` or an API client to send requests. The health endpoint does not test the database or Azure OpenAI.

The alternative Compose setup below uses host port 5432; use it only if that port is free. It also requires the `dotnet-ef` tool to be installed separately. Prerequisites: .NET 11 SDK, Docker Desktop, and an Azure OpenAI resource (one chat and one embedding deployment, 1536 dimensions).

```powershell
docker compose up -d db

$p = "src/MultiPurposeEvent.Api"
dotnet user-secrets init --project $p
dotnet user-secrets set "Ai:Endpoint" "https://YOUR-RESOURCE.openai.azure.com/" --project $p
dotnet user-secrets set "Ai:ChatDeployment" "YOUR-CHAT-DEPLOYMENT" --project $p
dotnet user-secrets set "Ai:EmbeddingDeployment" "YOUR-EMBEDDING-DEPLOYMENT" --project $p
dotnet user-secrets set "Ai:ApiKey" "YOUR-KEY" --project $p          # local only; Azure uses Managed Identity
dotnet user-secrets set "Auth:ApiKeys:0" "choose-a-long-random-service-key" --project $p
dotnet user-secrets set "Admin:ApiKey" "choose-a-different-long-random-value" --project $p

.\scripts\Test-Ai.ps1
$env:ConnectionStrings__Default = "Host=localhost;Port=5432;Database=mpe_ai;Username=mpe;Password=mpe_dev_password"
dotnet ef database update --project src\MultiPurposeEvent.Infrastructure --startup-project src\MultiPurposeEvent.Infrastructure
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project $p --no-launch-profile --urls http://localhost:5000

# second terminal: sample event
Get-Content seed.sql | docker compose exec -T db psql -U mpe -d mpe_ai
```

Set `@apiKey` and `@adminKey` in `src/MultiPurposeEvent.Api/requests.http` to the configured keys, then run the calls in order. Sentiment training needs at least 30 analysed feedback rows and recommender training needs at least 20 interactions; the sample calls alone do not supply them.

Everything in containers: copy `.env.example` to `.env`, fill it, then `docker compose up --build`
(API on port 5000, MCP server on port 5100).

The initial migration is for a new database. Existing databases created with `EnsureCreated` have no migration history; back up and baseline them separately before applying migrations. Do not remove an existing database or volume to work around this.

For PostgreSQL integration tests, set `MPE_TEST_POSTGRES` to a **dedicated disposable** database on a pgvector-enabled PostgreSQL server. The test collection applies migrations, including the vector extension, before its tests; the test database user must have permission to create the extension. Tests write and delete rows. Without the variable, PostgreSQL-dependent tests are skipped. CI supplies its own database. See [test evidence and commands](docs/ARCHITECTURE.md#verification).

On Windows, `.\scripts\Test-Ai.ps1` builds and tests in the separate `Test` configuration so it does not overwrite the usual running `Debug` or `Release` API assemblies. Extra `dotnet test` options can be passed to the script, such as `--filter 'FullyQualifiedName~QuestionSourceRetrieverTests'`. If the API itself uses the `Test` configuration, stop it or use another configuration instead. Running processes must be restarted to load newly built application code.

## Use it from another project

| Way | How |
|---|---|
| REST | Call `/api/...` with header `X-Api-Key` |
| .NET client | `dotnet pack src/MultiPurposeEvent.Ai.Client`, then `services.AddMpeAiClient(...)` |
| MCP | See `docs/MCP-GUIDE.md` (`.vscode/mcp.json` included) |
| Container | `docker build --build-arg PROJECT=MultiPurposeEvent.Api .` (or `MultiPurposeEvent.Mcp`) |

API keys are for service-to-service calls. A browser app should call your own backend, not hold the key.

### Use the main application's JWT

The AI API supports the `MultiPurposeEventSolution` issuer's HS256 access tokens in opt-in JWT mode. First deploy the issuer's registration fix, audit existing administrator assignments, and rotate the previously published signing secret everywhere; changing the checked-in files does not revoke tokens or rotate deployed keys. Use the same newly generated, strong secret (at least 32 UTF-8 bytes), issuer and audience in both services, supplied through protected configuration. The issuer's development and production audience settings may differ; match the active environment exactly. Never paste secrets or tokens into Git or support messages.

For local development, after `dotnet user-secrets init` for both projects, set `Jwt:Secret`, `Jwt:Issuer` and `Jwt:Audience` on both projects using the same values. Then set `Auth:Mode` to `Jwt` on `src/MultiPurposeEvent.Api`; restart both services. In hosted environments use a secret manager and environment-specific configuration. HS256 shares signing authority with every service holding the key; asymmetric signing with a public verification key is preferable for production.

Example from this repository's root (replace the issuer project path and placeholders locally; do not share the secret):

```powershell
$issuer = "C:\path\to\MultiPurposeEventSolution\App.API\App.API.csproj"
$ai = "src\MultiPurposeEvent.Api\MultiPurposeEvent.Api.csproj"
dotnet user-secrets init --project $issuer
dotnet user-secrets init --project $ai
# Set Jwt:Secret to the same new random secret in each project using user-secrets.
dotnet user-secrets set "Jwt:Issuer" "AppAPI" --project $issuer
dotnet user-secrets set "Jwt:Issuer" "AppAPI" --project $ai
dotnet user-secrets set "Jwt:Audience" "AppAPI" --project $issuer
dotnet user-secrets set "Jwt:Audience" "AppAPI" --project $ai
dotnet user-secrets set "Auth:Mode" "Jwt" --project $ai
```

`AppAPI` is the example development audience; do not override a deployed issuer's values without coordinating the change. The secret must be set separately on both projects.

Chat sentiment sends comment text in a JSON-framed prompt with readable Unicode, so Hindi is not reduced to escaped sequences that the local model may misclassify. JSON framing does not eliminate prompt injection, and labels remain model-dependent estimates. See [local integration troubleshooting](docs/MULTIPURPOSE-INTEGRATION.md#local-ollama-provider).

For deployments that need the main application's server-to-server sentiment, writing-review and public question clients alongside user-isolated JWT operations, `Auth:Mode` can instead be set to `Hybrid`. Configure the same JWT settings and at least one `Auth:ApiKeys` service key. In Hybrid mode a valid service key is accepted only for `POST /api/ml/sentiment`, `POST /api/sentiment/chat`, `POST /api/writing/review` and `POST /api/questions/answer`; all other AI routes require a valid user JWT, and admin routes additionally require the admin claim. Writing review sends the submitted draft to the configured model provider; use appropriate consent and data-handling controls. The main application retrieves current public sources for questions; AI event recommendations and event-based agents remain separate features.

Sign in through the main application's `POST /api/Token/generate-token`, then send its **access token** as `Authorization: Bearer <access-token>` to the AI API over HTTPS. JWT mode validates HS256, issuer, audience, signature and expiry, requires the issuer's positive integer `UserId`, and requires `IsAdmin=True` for admin endpoints. API-key mode remains the default and does not provide user isolation. In JWT mode, call `GET /api/me` to obtain the deterministic AI GUID corresponding to the integer user ID; use that GUID for interaction and recommendation requests. Feedback is attributed to the token user. GUIDs from the prototype are not automatically migrated or associated with issuer users.

Conversation history is stored in PostgreSQL and scoped to the JWT user. Apply the `AddConversations` migration before using either agent. Each conversation retains the last 20 messages, with a maximum of 8,000 characters per message, and expires seven days after its last successful update. An hourly job deletes up to 5,000 expired conversations per instance; monitor cleanup and database capacity. Concurrent updates return HTTP 409 instead of silently overwriting one another; retrying the request reloads the latest history and invokes the model again. Missing, expired, or other users' conversation IDs return 404. Process-local history from earlier versions is not migrated. API-key mode has no per-user isolation: callers sharing a key share the anonymous conversation namespace. The browser examples and typed .NET client do not yet manage bearer tokens or refresh; integrate them through an authenticated backend or add a token-aware client.

## Production readiness
This is a prototype, not a production-ready service. Do not expose it to untrusted users in its current form.
Direct package versions are pinned; Semantic Kernel 1.83.0 requires the prerelease Azure.AI.OpenAI 2.9.0-beta.1.
Review that prerelease dependency, lock transitive dependencies, and assess package support and security before release.

Important work still required:
1. Establish and test database backup and recovery. An initial migration exists and PostgreSQL rollback and concurrent ingestion are tested; plan a separate, verified baseline for any existing `EnsureCreated` database before applying it.
2. Review and test JWT issuer trust, deployed key rotation and existing admin assignments; event access is currently shared by all authenticated users. API-key mode does not provide user isolation and Development allows unauthenticated API access when no keys are configured.
3. Monitor the shared conversation store's expiry cleanup and capacity, and define access controls, backup retention and deletion policies for feedback and conversation data. Per-conversation size and expiry do not impose a global storage quota.
4. Configure TLS, managed identity or a secret store, separate credentials and gateway rate limits for API and MCP. The bundled Compose database credentials are for local development only.
5. Expand PostgreSQL integration coverage and add Azure OpenAI, MCP, API, client and container integration tests; load-test and profile retrieval, training and inference. Current health checks do not check dependencies.
6. Define prompt-injection defenses, model evaluations, monitoring, token budgets and data-handling policies. LLM output is untrusted; malformed feedback analysis now fails rather than becoming training data.
7. Fix and measure scaling limits: model files are local to each instance, training reads datasets into memory, summary counts are capped, and recommendations consider a bounded candidate set.
8. The React files are examples without a bundled build or authenticated backend. Browsers must not be given service API keys.

## Status
On 2026-12-14 the AI test suite passed 61 tests against a fresh dedicated PostgreSQL 17 test database, with migrations applied automatically. The main API passed 89 tests; eight selected Angular tests passed, and the Angular build succeeded with budget warnings. See [verification](docs/ARCHITECTURE.md#verification) for scope and limitations. These automated results do not prove a live AI-provider call, performance or production readiness.
