# Architecture, development and verification

This document describes the code in the three local repositories reviewed on 2026-12-14. It separates implemented flows from live results and production requirements. See the [developer guide](DEVELOPER-GUIDE.md) for project structure, the [integration walkthrough](MULTIPURPOSE-INTEGRATION.md) for Windows setup, [testing and results](TESTING-AND-RESULTS.md) for outputs and troubleshooting, and the [portfolio guide](../PORTFOLIO.md) for a demonstration script.

## System context

```mermaid
flowchart LR
	Browser["Angular browser app"] -->|"public requests / user JWT"| API
	subgraph Main["Main API - .NET 10"]
		API["Controllers and composition"] --> App["Application orchestration"]
		App --> Domain["Domain use cases and ports"]
		API --> Infra["Infrastructure adapters"]
		Infra -. "implements" .-> Domain
		Infra --> Poetry["ML.NET public-poetry model and trainer"]
	end
	Infra --> SQL[("SQL Server: creativity, media, messages")]
	Poetry -->|"public corpus and reactions"| SQL
	Infra -->|"server-side service key"| AI["MultiPurposeEvent.Ai API - .NET 11"]
	AI --> PG[("PostgreSQL / pgvector")]
	AI --> Local["AI ML.NET sentiment and event recommender"]
	AI --> Provider["Local Ollama or configured provider"]
	MCP["MCP client"] --> Server["Independent MCP server"]
	Server --> PG
	Server --> Provider
```

The frontend and main API are separate repositories: [Angular](https://github.com/Pauanesh-Kumar/Pauanesh-Kumar-MultiPurposeEvent-UI) and [main application](https://github.com/Pauanesh-Kumar/MultiPurposeEventSolution). This repository provides the AI service, a typed .NET client, MCP server and example React components. The React examples are not the Angular application. The main API and AI service use different databases and run independently.

| User feature | Angular / main API | AI service or model | Boundary |
|---|---|---|---|
| Public questions | `/questions` -> `POST /api/public-questions` | `POST /api/questions/answer`, embeddings, temporary pgvector search and chat | Up to 50 recent public works, up to 5 returned sources; not a persistent index of all creativity |
| Writing review | Create/edit screen -> authenticated `POST /api/writing-assistant/review` | `POST /api/writing/review`, chat provider | Explicit user request; suggestions are not applied automatically; draft goes to the provider |
| Author feedback | Author-only creativity summary | `POST /api/ml/sentiment` or `POST /api/sentiment/chat` | Main API checks ownership; reactions remain available when AI is unavailable |
| Poetry discovery | Public feed -> `GET /api/creativity-recommendations` (`/api/poetry-recommendations` is an alias) | Main API local ML.NET word vectors and cosine similarity | Separate from AI event recommendations; positive reactions seed results, otherwise recent items |
| Event features | Direct AI API / client, not claimed as Angular features | Event RAG, feedback, two agent implementations, event recommendations and MCP | Require their own data, configuration and authorization |
| Messages | Angular `/messages`, main API and SQL Server | No AI | User-to-user messaging, not an AI chatbot |

## Public-question sequence

```mermaid
sequenceDiagram
	participant U as Angular visitor
	participant M as Main API / SQL Server
	participant A as AI API
	participant P as Chat and embedding provider
	participant D as PostgreSQL pgvector
	U->>M: POST question (max 1000 characters)
	M->>M: Read up to 50 recent public works
	M->>A: Question and bounded public excerpts, service key
	A->>P: Embed question and candidate texts
	A->>D: Search transaction-scoped temporary vector table
	D-->>A: Up to five IDs passing similarity threshold
	A->>P: Generate answer with selected sources
	A-->>M: Answer and selected IDs
	M->>M: Validate IDs and citations, then reread all sent works
	M-->>U: Answer and source metadata, or 409 if a source changed
```

The main API truncates each source text to 3,000 characters. Candidate retrieval is bounded and does not search older works. The temporary table is dropped at transaction end. The main API rejects changed or newly private sources before returning the response, but information that was public when sent may already have reached the provider. The list identifies retrieved sources, not necessarily every source cited in the answer. Syntactically valid references do not guarantee factual correctness. Embedding up to 51 inputs per request adds latency and provider cost.

## Data, identity and security

- Browser credentials authenticate to the main API. AI service keys remain server-side. The main API performs the ownership check for author feedback; its public question endpoint is rate-limited.
- AI `ApiKey` mode is shared service authentication, not per-user isolation. `Jwt` mode validates the main issuer's token; `Hybrid` allows service keys only for the four documented sentiment, writing and question POST endpoints while other routes require JWT. Admin access is separately checked. See the [README](../README.md#use-the-main-applications-jwt) for issuer and key-rotation requirements.
- AI agent conversations are PostgreSQL-backed. JWT mode scopes them to the authenticated user; API-key mode shares an anonymous namespace. History is capped at 20 messages, each at 8,000 characters, expires after seven days and uses versioned updates; concurrent updates can return 409. Hourly cleanup is bounded, not a global storage quota.
- Sentiment chat, writing review and public questions transmit content to the configured model provider. Obtain consent, avoid sensitive inputs and define retention rules. Treat provider output and user-supplied sources as untrusted. Request limits and citation checks do not eliminate prompt injection or hallucinations.
- Poetry recommendations are based on a process-local snapshot of at most 1,000 public works, refreshed every minute. A visitor identifier is not an authenticated identity. Model data and sentiment caches are process-local.
- Use HTTPS, restricted networks, secret management and separate least-privilege credentials outside local development. Do not commit keys or tokens. The health endpoint checks process responsiveness, not database, model or provider readiness.

## Development and operation

1. Install the SDKs and dependencies described in each repository; the main API targets .NET 10 and the AI service targets .NET 11. Configure the main application's SQL Server and JWT issuer separately from the AI PostgreSQL database.
2. Follow [local AI setup](LOCAL-RUN.md) and [integration setup](MULTIPURPOSE-INTEGRATION.md). Configure either Azure OpenAI or the loopback-only Ollama provider, using a chat model and compatible 1,536-dimensional embeddings. Changing embedding models requires a separate event knowledge store or a safe rebuild; unlike event knowledge, question vectors are temporary.
3. Configure main API `AiSentiment` and `AiWriting` URLs and matching server-side keys; questions reuse `AiWriting`. Start the database and AI API, main API, then Angular. Verify actual printed ports and never expose development keys.
4. Exercise each feature with authorized demo data. For ML.NET sentiment, train on sufficient representative labelled AI feedback; synthetic training tests demonstrate the pipeline, not real-world quality. Chat inference may be slow or billable.
5. Migrate new databases with reviewed EF migrations. Existing `EnsureCreated` databases require a separate verified baseline and backup. Do not delete a database or volume as a workaround.

## Verification

Results from this documentation review on 2026-12-14; these are not deployment guarantees:

| Check | Result | Scope and caveats |
|---|---|---|
| AI .NET tests | 61 passed, 0 skipped | Fresh dedicated PostgreSQL 17 pgvector database; the collection applies migrations automatically. Provider tests use fakes. A separate fresh database also passed all four question-retriever tests when run alone. |
| Main API .NET tests | 89 passed, 0 skipped | `App.Infrastructure.Tests`; one existing CS8620 nullability warning. |
| Angular feature tests | 8 passed | Question, poetry recommendations and author summary (6), and writing review (2); ChromeHeadless with mocks. Not the entire Angular suite. |
| Angular production build | Succeeded | Initial bundle and public-feed style budget warnings; outdated browser-mapping warning. |
| Local process response | Angular `/questions` and AI `/` returned HTTP 200 | Does not establish live AI inference, SQL Server connectivity, authorization or browser interaction. |

Example commands from the respective repository roots (substitute your actual checkout paths). For the AI tests, provision a **dedicated disposable** PostgreSQL database on a server with pgvector installed and set `MPE_TEST_POSTGRES` only in the test shell. The collection applies migrations before its tests, and its database user needs permission to create the vector extension. Tests modify that database; never point them at your development or production database. Remove the environment variable when finished.

```powershell
# AI repository, after provisioning a disposable test DB
$env:MPE_TEST_POSTGRES = '<test-only connection string>'
.\scripts\Test-Ai.ps1
Remove-Item Env:MPE_TEST_POSTGRES

# Main repository
dotnet test App.Infrastructure.Tests\App.Infrastructure.Tests.csproj -c Release

# Angular repository
npm test -- --watch=false --browsers=ChromeHeadless --include='src/app/Public/Questions/questions.component.spec.ts' --include='src/app/Public/Home/creativity-recommendations.component.spec.ts' --include='src/app/User/Creativity/summary/creativity-summary.component.spec.ts' --include='src/app/User/Creativity/writing-review/writing-review.component.spec.ts'
npm run build
```

The test script uses the separate `Test` build configuration to avoid replacing assemblies used by an API running in `Debug` or `Release`; it was verified while the existing API process remained running. Use a different configuration if the API is itself running in `Test`. Without `MPE_TEST_POSTGRES`, database-dependent tests are skipped. Test results are subject to environment and code changes. Run live, consented end-to-end checks for the selected provider and databases independently; no real inference request or performance measurement was performed in this review.

## Screenshots and demonstration evidence

No application screenshots are included in this documentation update: existing image assets and generated captures could not be visually inspected in this environment, so their contents and privacy cannot be verified. For publishable evidence, capture and inspect screenshots yourself using an isolated demo account and consented synthetic data:

1. Public `/questions` page and a real answer with visible public sources; identify the model/provider and do not claim sources guarantee correctness.
2. Writing-review request and suggestions, with a non-sensitive sample draft.
3. Author summary showing reaction counts and sentiment status, plus a separate untrained/unavailable example if applicable.
4. Public poetry recommendations and their `similar` or `recent` state when available.

Crop browser chrome and remove tokens, email addresses, names, private drafts, IDs or other identifying information. Do not fabricate responses or expose developer tools containing secrets. Record capture date, configuration, and whether each image is a live result or a mock. Add reviewed screenshots to the repository and link them from the README only after inspection.

## Before production

Review JWT trust and authorization for event data, rotate any exposed issuer keys and audit administrators; test model-provider and MCP integration, deletion and retention; implement and rehearse backups and recovery; verify migrations for existing databases; configure TLS, secret storage, observability and dependency readiness; perform security, load, cost and model-quality evaluations. Review the prerelease Azure OpenAI dependency and model-file distribution. No throughput, latency, accuracy or cost-saving targets have been measured here.
