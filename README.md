# MultiPurposeEvent.Ai

One consolidated AI (Artificial Intelligence) solution for the MultiPurposeEvent application, built with .NET 11, C# 15,
Clean Architecture, the Mediator pattern, EF Core (Entity Framework Core), PostgreSQL + pgvector, ML.NET, Semantic Kernel and MCP (Model Context Protocol).
It can run as a REST (Representational State Transfer) API, as an MCP server, or be used from any .NET project through a typed client.

Start with `PORTFOLIO.md` (what each skill proves, demo script, interview answers) and `docs/MCP-GUIDE.md`.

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
| Free local sentiment | ML.NET classifier | `POST /api/ml/sentiment` |
| Recommendations | ML.NET matrix factorization | `GET /api/users/{id}/recommendations` |
| Admin | ingest, train (two models) | `POST /api/admin/...` |
| MCP tools | ModelContextProtocol SDK | `/mcp` or `--stdio` |

## Run it (PowerShell)

Prerequisites: .NET 11 SDK, Docker Desktop, an Azure OpenAI resource (one chat and one embedding deployment, 1536 dimensions).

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

dotnet build
dotnet test
$env:ConnectionStrings__Default = "Host=localhost;Port=5432;Database=mpe_ai;Username=mpe;Password=mpe_dev_password"
dotnet ef database update --project src\MultiPurposeEvent.Infrastructure --startup-project src\MultiPurposeEvent.Infrastructure
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project $p --urls http://localhost:5000

# second terminal: sample event
Get-Content seed.sql | docker compose exec -T db psql -U mpe -d mpe_ai
```

Set `@apiKey` and `@adminKey` in `src/MultiPurposeEvent.Api/requests.http` to the configured keys, then run the calls in order. Sentiment training needs at least 30 analysed feedback rows and recommender training needs at least 20 interactions; the sample calls alone do not supply them.

Everything in containers: copy `.env.example` to `.env`, fill it, then `docker compose up --build`
(API on port 5000, MCP server on port 5100).

The initial migration is for a new database. Existing databases created with `EnsureCreated` have no migration history; back up and baseline them separately before applying migrations. Do not remove an existing database or volume to work around this.

To run PostgreSQL integration tests, set `MPE_TEST_POSTGRES` to a **dedicated disposable** pgvector database before running `dotnet test`. These tests apply migrations and write and delete test rows. Without the variable they are reported as skipped. CI supplies its own database.

## Use it from another project

| Way | How |
|---|---|
| REST | Call `/api/...` with header `X-Api-Key` |
| .NET client | `dotnet pack src/MultiPurposeEvent.Ai.Client`, then `services.AddMpeAiClient(...)` |
| MCP | See `docs/MCP-GUIDE.md` (`.vscode/mcp.json` included) |
| Container | `docker build --build-arg PROJECT=MultiPurposeEvent.Api .` (or `MultiPurposeEvent.Mcp`) |

API keys are for service-to-service calls. A browser app should call your own backend (or use JWT), not hold the key.

## Production readiness
This is a prototype, not a production-ready service. Do not expose it to untrusted users in its current form.
Direct package versions are pinned; Semantic Kernel 1.83.0 requires the prerelease Azure.AI.OpenAI 2.9.0-beta.1.
Review that prerelease dependency, lock transitive dependencies, and assess package support and security before release.

Important work still required:
1. Establish and test database backup and recovery. An initial migration exists and PostgreSQL rollback and concurrent ingestion are tested; plan a separate, verified baseline for any existing `EnsureCreated` database before applying it.
2. Implement authenticated identities and authorization for each event, user, admin action and conversation. API keys currently identify services, not users; conversation IDs alone do not provide isolation. Development allows unauthenticated API access when no keys are configured.
3. Use a bounded, shared conversation store with expiration and concurrency handling. Protect feedback and conversation data with an appropriate retention policy.
4. Configure TLS, managed identity or a secret store, separate credentials and gateway rate limits for API and MCP. The bundled Compose database credentials are for local development only.
5. Expand PostgreSQL integration coverage and add Azure OpenAI, MCP, API, client and container integration tests; load-test and profile retrieval, training and inference. Current health checks do not check dependencies.
6. Define prompt-injection defenses, model evaluations, monitoring, token budgets and data-handling policies. LLM output is untrusted; malformed feedback analysis now fails rather than becoming training data.
7. Fix and measure scaling limits: model files and conversation memory are local to each instance, training reads datasets into memory, summary counts are capped, and recommendations consider a bounded candidate set.
8. The React files are examples without a bundled build or authenticated backend. Browsers must not be given service API keys.

## Status
The solution builds and the unit and PostgreSQL integration tests run locally with .NET 11. Both container images build and their health endpoints respond, but those health checks do not verify external dependencies. Azure OpenAI, MCP protocol and end-to-end integrations still require verification. A local Git repository has been initialized, but no files have been committed; review files and secrets before committing or pushing.
