# Developer guide: Angular, main API and AI service

This guide explains how to navigate and extend the three applications. For a first run, follow [the integration walkthrough](MULTIPURPOSE-INTEGRATION.md); for data flows and security boundaries, see [architecture](ARCHITECTURE.md). All paths below are relative to the named repository, not to the location of this document.

## 1. Understand the three repositories

| Repository | Purpose | Important directories |
|---|---|---|
| [Angular UI](https://github.com/Pauanesh-Kumar/Pauanesh-Kumar-MultiPurposeEvent-UI) | Browser screens, forms, routing and HTTP clients | `src\app\Public`, `src\app\User`, `src\app\Services`, `src\environments` |
| [Main API](https://github.com/Pauanesh-Kumar/MultiPurposeEventSolution) | Accounts, JWTs, creativity, visibility, reactions and AI integration | `App.API`, `App.Application`, `App.Domain`, `App.Infrastructure`, `App.Infrastructure.Tests` |
| [AI service](../README.md) | AI models, event features, semantic retrieval, conversation storage and MCP | `src\MultiPurposeEvent.Api`, `.Application`, `.Infrastructure`, `.Domain`, `.Mcp`, `.Ai.Client`, `tests\MultiPurposeEvent.Tests` |

They are separate Git repositories. In some local checkouts the Angular repository is located under the main solution as `App.Presentation`, but a backend-only clone does not include it. Check out and update each repository separately. Their branch names, running ports and environment-specific settings may differ.

The main API owns SQL Server data and decides who can read or change creativity. The AI API uses its own PostgreSQL/pgvector database for AI event data and conversations. Angular calls the main API, while the main API calls AI server-to-server. A user token is not the same thing as the AI service key; neither belongs in committed files or screenshots.

## 2. Follow a feature from screen to data

### Public questions

1. Angular `src\app\Public\Questions\questions.component.ts` collects a question; `src\app\Services\assistant-messaging.service.ts` sends it to the main API.
2. Main `App.API\Controllers\PublicQuestionsController.cs` selects recent public works, sends bounded excerpts using `AiWriting` configuration, validates returned IDs and rereads all sent sources before returning a result.
3. AI `src\MultiPurposeEvent.Api\Endpoints.cs` dispatches `/api/questions/answer` to `PublicQuestionHandler` in `src\MultiPurposeEvent.Application\Features\PublicQuestions.cs`.
4. `src\MultiPurposeEvent.Infrastructure\Persistence\QuestionSourceRetriever.cs` embeds the question and candidates and searches a transaction-scoped pgvector table. The chat provider generates the answer; the main API returns source metadata for links.

The retrieval is bounded to recent public works; it is not the persistent event knowledge index. Answers and citation contents require human verification. See [the sequence diagram](ARCHITECTURE.md#public-question-sequence).

### Writing review

Angular `src\app\User\Creativity\writing-review\writing-review.component.ts` sends the current text only on an explicit click. Main `App.API\Controllers\WritingAssistantController.cs` requires a signed-in user and forwards the text with the service key. AI `src\MultiPurposeEvent.Application\Features\WritingReview.cs` uses the chat provider and returns a suggestion. The UI displays the result separately; it never automatically replaces the draft. Text can leave the application for the provider, so use only content approved for that provider.

### Author feedback and sentiment

Angular `src\app\User\Creativity\summary\creativity-summary.component.ts` loads the summary through `CreativityService`. Main `App.API\Controllers\CreativityFeedbackController.cs` uses the authenticated `UserId`, and its feedback service checks ownership. `App.Infrastructure\ExternalServices\AiSentimentClient.cs` sends bounded uncached comment texts to AI, using ML.NET or chat mode. Reaction counts are separate from AI comment sentiment. The UI performs bounded follow-up requests for pending comments; the main API caches results in memory for 24 hours.

### Poetry and event recommendations

The Angular public feed uses `src\app\Public\Home\creativity-recommendations.component.ts`. Main `App.API\Controllers\CreativityRecommendationsController.cs` uses the Domain recommendation port, implemented by `App.Infrastructure\Recommendations\CreativityRecommendations.cs` and `CreativityRecommendationModel.cs`. `App.Infrastructure\Recommendations\CreativityRecommendationTrainer.cs` refreshes the local ML.NET word-feature snapshot periodically. This is different from the AI API's event recommendation handler and matrix-factorization model. The browser visitor ID is not a trusted account identity.

### Event agents and MCP

The AI API exposes `/api/ask`, `/api/agent/chat` and `/api/agent/sk-chat` separately from the Angular creativity screens. `src\MultiPurposeEvent.Application\Features\Agent.cs` connects model calls, tools and conversation storage. MCP has a separate host under `src\MultiPurposeEvent.Mcp`; use [MCP-GUIDE.md](MCP-GUIDE.md) for its transport and configuration. Angular `/messages` is user-to-user messaging, not an AI agent.

## 3. Development configuration map

| Setting | Where configured | Purpose |
|---|---|---|
| `apiAddress` | Angular `src\environments\environment.ts` | Main API URL including `/api`; current local source uses `https://localhost:7074/api` |
| `ConnectionStrings:DatabaseConnection` | Main API | SQL Server connection for users and creativity |
| `Jwt:Secret`, `Jwt:Issuer`, `Jwt:Audience` | Main API; also AI API if using `Jwt` or `Hybrid` | Token issuing and validation; values must agree for the active environment |
| `AiSentiment:BaseUrl`, `AiSentiment:ApiKey`, `AiSentiment:Mode` | Main API | AI service location, service credential and `MlNet` or `Chat` mode |
| `AiWriting:BaseUrl`, `AiWriting:ApiKey` | Main API | AI service location and credential for writing review and public questions |
| `ConnectionStrings:Default` | AI API | PostgreSQL database connection |
| `Ai:Provider`, `Ai:Endpoint`, `Ai:ChatDeployment`, `Ai:EmbeddingDeployment` | AI API | Chat and embedding provider selection; Azure credentials or identity are configured separately |
| `Auth:Mode`, `Auth:ApiKeys`, `Admin:ApiKey` | AI API | Service/user authentication and API-key-mode administration |

Use local user secrets for development and a secret manager for deployment. Environment variables override user secrets. Angular environment files are sent to browsers and must contain no secrets. HTTPS is required between services outside Development; loopback HTTP is supported for local development. CORS controls browser origins, not server-to-server authorization. See the [integration walkthrough](MULTIPURPOSE-INTEGRATION.md) for exact commands, provider configuration, migrations and startup order.

## 4. Change a feature safely

1. Identify the UI route and HTTP service, main API controller and domain/repository boundary, and any AI endpoint and handler involved. Do not assume both databases contain the same entities.
2. Update request/response types and validation together across the participating applications. Main API JSON responses are wrapped by `CommonResponseMiddleware` in `Success`, `Data` and `Message` for applicable JSON responses; AI API response bodies are separate. Check the actual endpoint and HTTP status rather than assuming every response is wrapped.
3. Put authorization and visibility checks on the server. Keep service keys server-side; make provider data transfer clear to users.
4. Add focused tests in the relevant repository and run the [test workflow](TESTING-AND-RESULTS.md). Test success, validation, access denial, provider failure and privacy/visibility changes when relevant.
5. Update these guides and each affected repository's own documentation. Review the diff independently in each repository before committing.

## 5. Concepts used in this project

- **JWT:** signed access token; the main API issues it and enforces authorization. The AI service can also validate it in `Jwt` or `Hybrid` mode.
- **Embedding:** numerical representation of text. Similar vectors can help retrieve relevant text; model and dimension must match.
- **RAG:** retrieval-augmented generation: retrieve relevant context, then provide it to a language model. Retrieval does not guarantee a correct answer.
- **Agent:** model-assisted workflow that can select from supplied tools. It is not equivalent to a simple single-response chat call.
- **MCP:** protocol exposing tools to compatible clients; this project hosts a separate MCP server.
- **ML.NET:** .NET machine-learning library used here for local sentiment and recommendation workflows. A model must be trained or refreshed as appropriate.
- **Migration:** versioned database schema change. Back up existing databases and follow the relevant repository's upgrade instructions; do not reset data to make a demonstration work.
