# MultiPurposeEvent integration: local setup and demonstration

This guide describes the integration currently present in the local checkouts. It is a prototype, not a production deployment or a claim that Azure OpenAI and SQL Server have been end-to-end verified. Never share credentials, user data or tokens in issues, screenshots or chat.

For project responsibilities and code locations, read the [developer guide](DEVELOPER-GUIDE.md). For expected outputs, test commands and troubleshooting, read [testing and results](TESTING-AND-RESULTS.md). The example paths and ports below are local examples, not requirements; use your checkout paths and actual running addresses.

## What is actually connected

```mermaid
flowchart LR
	UI["Angular author summary"] -->|"JWT: GET feedback-summary"| Main["Main API: author ownership check"]
	Main --> SQL[("SQL Server: reactions and comments")]
	Main -->|"service key: sentiment POST"| AI["Separate AI API"]
	AI -->|"MlNet mode"| Model["Trained AI ML.NET sentiment model"]
	AI -->|"Chat mode"| Provider["Local Ollama or configured chat provider"]
	Main --> Cache["Process-local label cache"]
```

The main API checks authorship before sending comments to AI. The API returns reaction counts even when AI is unavailable. At most 200 recent comments are loaded; by default each summary request classifies up to 15 uncached texts in ML.NET mode or five in chat mode. `AiSentiment:MaxNewTextsPerRequest` can override the default, clamped to 1–50; results are cached in memory for 24 hours. Refreshing can classify more; the cache is per process and is lost on restart. The default ML.NET mode requires a trained model. Alternatively set main API `AiSentiment:Mode` to `Chat` to call `/api/sentiment/chat` using the configured chat provider, and set `AiSentiment:TimeoutSeconds` to allow for inference. Chat mode provides an estimated label without a confidence score; results may be inaccurate and need human review. Calls send comments to the configured provider, which may be remote; obtain consent and avoid sensitive content. The timeout defaults to five seconds and processing stops on a failure or rate limit. Reaction-based sentiment is separate from comment sentiment.

The Angular page does **not** call Azure OpenAI directly. This integration uses a service key, not the user's JWT: the AI service can use `ApiKey` mode or opt-in `Hybrid` mode. In `Hybrid` mode the service key authorizes sentiment, writing review and public questions; user-bound AI operations require JWT. The browser must never receive the service or admin key. The AI API is a separate application and its event, feedback and training data are in PostgreSQL, not the main application's SQL Server. No automatic import of creativity comments into the AI training set is implemented. Event recommendations and agents remain separate from the creativity application.

Angular `/questions` sends questions to the main API, which forwards excerpts from up to 50 newest public SQL Server creations to `POST /api/questions/answer`. The AI service embeds the question and candidates, uses a transaction-scoped PostgreSQL pgvector table to select up to five similar works, and returns their IDs. The main API rechecks the supplied sources before returning the answer. This bounded semantic retrieval does not search older works or maintain a persistent creativity index. It requires a working chat deployment and a 1,536-dimensional embedding deployment; embedding up to 51 inputs per question adds provider cost and latency. AI answers and citations may be incorrect, and data public when retrieved can reach the model provider before a later visibility change. Angular `/messages` is separate from AI: authenticated users exchange messages stored in SQL Server, polling every 10 seconds. Each can delete their own copy; only messages deleted by both parties are physically removed. Apply the main API's direct-messages SQL script first. These paths require live end-to-end testing against the configured services.

The Angular create and edit screens also have an optional writing-review button. It sends the current text through authenticated main API `POST /api/writing-assistant/review` to AI `POST /api/writing/review`, which requires a configured chat model. The user must explicitly request a review, and suggestions are never applied automatically. The text may be a private draft and is transmitted to the configured model provider; follow the deployment's data-handling and retention policy and do not submit sensitive material without permission. The chat-client logging middleware has been removed to avoid logging prompts. This flow has mocked tests but has not been verified against a live provider in this documentation run.

The public feed also calls main API `GET /api/creativity-recommendations` (`/api/poetry-recommendations` remains an alias). A background trainer refreshes a local ML.NET word-feature snapshot of up to 1,000 public poems every minute; positive visitor reactions seed cosine similarity, with recent items as fallback. The visitor ID is not a trusted user identity. This is distinct from the AI API's event matrix-factorization recommender.

## 1. Prerequisites and databases

1. Install .NET 10 and 11 SDKs, a supported Node.js version, Docker Desktop and a SQL Server instance. The two backends target different .NET versions. Use supported patched runtimes: the main .NET 10 installation must be 10.0.16 or later and the AI .NET 11 runtime 11.0.1 or later for the advisory GHSA-jhxf-6qff-p2jg. Update deployed/container runtimes separately.
2. The main application needs its **existing** SQL Server schema, including the creativity and interactions tables. Follow the main repository README's database instructions and SQL upgrade order. The scripts do not create the entire legacy database. Back up the database and test upgrades on an isolated copy before applying them; never delete existing data to get the demo working.
3. For the AI service, follow [LOCAL-RUN.md](LOCAL-RUN.md) to start the dedicated pgvector database at `127.0.0.1:15439` and apply its migrations. If already created, run `docker start mpe-ai-local-db` rather than creating it again. PostgreSQL is separate from SQL Server.
4. Open the AI solution in one Visual Studio instance and the main solution in another, or use separate terminals. Start the frontend separately. Ensure the main app uses the `https` launch profile and the AI app uses its normal Development profile.

## 2. Configure secrets locally

From PowerShell, replace the example paths if your checkout locations differ:

```powershell
$ai = "E:\AI_ML\AIML_Projects\MultiPurposeEventAI\MultiPurposeEvent.Ai\MultiPurposeEvent.Ai\src\MultiPurposeEvent.Api\MultiPurposeEvent.Api.csproj"
$main = "E:\Visual Studio 2022 projects and Apps\Angular_CoreWebApp_Project\MultiPurposeEventSolution\App.API\App.API.csproj"
dotnet user-secrets init --project $ai
dotnet user-secrets init --project $main
```

Configure the main API's `ConnectionStrings:DatabaseConnection` and `Jwt:Secret`, issuer and audience as described in its README. Use a new strong signing secret, rotate the previously exposed one in every deployed environment and audit administrator assignments. User secrets are local development storage, not a production secret manager.

For a new local server-to-server demonstration, generate a fresh random service key and a different admin key without printing them. The commands below **replace existing local key settings**: if your integration already works, keep the existing matched values instead of running this block. Coordinate a deliberate rotation with all consumers if replacing them. Run these commands in the same PowerShell session; they configure only local user secrets:

```powershell
$bytes = New-Object byte[] 32
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($bytes)
$serviceKey = [Convert]::ToBase64String($bytes)
$rng.GetBytes($bytes)
$adminKey = [Convert]::ToBase64String($bytes)
$rng.Dispose()
dotnet user-secrets set "Auth:Mode" "ApiKey" --project $ai
dotnet user-secrets set "Auth:ApiKeys:0" $serviceKey --project $ai
dotnet user-secrets set "Admin:ApiKey" $adminKey --project $ai
dotnet user-secrets set "AiSentiment:BaseUrl" "http://localhost:57227" --project $main
dotnet user-secrets set "AiSentiment:ApiKey" $serviceKey --project $main
dotnet user-secrets set "AiWriting:BaseUrl" "http://localhost:57227" --project $main
dotnet user-secrets set "AiWriting:ApiKey" $serviceKey --project $main
```

Keep that terminal open for the test commands below if you ran this block. If using existing configuration, supply the existing local service key in your test session without sharing it; do not generate a different value. Key values are temporarily held in process memory and passed to the local `dotnet` process; never paste them into source files, requests.http, a browser or screenshots. If the AI service runs at a different address, set both main API base URLs to match. For anything beyond local development use HTTPS between services, restricted networks, a managed secret store and separate least-privilege credentials. AI `ApiKey` mode is shared service authentication, not per-user isolation.

Set AI `ConnectionStrings:Default` to the dedicated local database using [LOCAL-RUN.md](LOCAL-RUN.md). The default provider is Azure OpenAI; configure its endpoint, deployments and credential using that guide. Azure calls can incur charges. Local sentiment inference itself does not call Azure.

### Local Ollama provider

Chat sentiment passes comments as readable Unicode inside a JSON-framed prompt. Local smoke checks of one positive, one negative and one neutral Hindi comment returned the expected labels; they do not establish general model accuracy. The handler test also checks that Hindi remains readable and JSON framing preserves quotes and newlines.

If the AI API returns an unavailable status, check `http://127.0.0.1:45678/health` (or its configured port) and run `ollama list`. A healthy API alone does not verify the model. If the expected models are missing, ensure the Ollama server was started with `OLLAMA_MODELS` pointing to the directory containing them, then restart that server; setting the variable in another terminal does not change an already-running process. For example, after stopping the existing Ollama server through its normal controls, run `$env:OLLAMA_MODELS = '<model-directory>'; ollama serve` in a terminal and keep it open. Do not start a second server on an occupied port. Check available RAM, virtual memory and GPU memory if model loading fails. After recovery, restart the main API to clear its process-local 24-hour sentiment cache and refresh the summary.

For local inference instead, install Ollama and pull `qwen2.5:3b` and `qwen3-embedding:4b` using `ollama pull`. Set the following local user secrets and restart the AI API:

```powershell
dotnet user-secrets set "Ai:Provider" "Ollama" --project $ai
dotnet user-secrets set "Ai:Endpoint" "http://127.0.0.1:11434/v1/" --project $ai
dotnet user-secrets set "Ai:ChatDeployment" "qwen2.5:3b" --project $ai
dotnet user-secrets set "Ai:EmbeddingDeployment" "qwen3-embedding:4b" --project $ai
dotnet user-secrets set "AiWriting:TimeoutSeconds" "300" --project $main
# Optional: use the chat model for comments instead of a separately trained ML.NET model.
dotnet user-secrets set "AiSentiment:Mode" "Chat" --project $main
dotnet user-secrets set "AiSentiment:TimeoutSeconds" "120" --project $main
```

Restart both APIs after changing their settings or rebuilding them. In chat mode, sentiment classification is an estimate without a confidence score; each uncached comment is processed separately and can take substantial time. The configured chat provider receives comment text, so only use an appropriately trusted provider and obtain consent. To use the trained ML.NET model instead, set `AiSentiment:Mode` to `MlNet`.

The Ollama endpoint is restricted to loopback HTTP; keep Ollama bound to loopback because it has no application authentication. The AI API requests 1,536 dimensions to match the pgvector schema. Only use an embedding model that supports that output size. Embeddings from different models are not comparable: use a separate knowledge database or safely rebuild all stored event embeddings when changing models; never silently mix old and new vectors. Public creativity retrieval uses temporary vectors and does not have this persistent-index issue. Local inference needs sufficient disk, RAM and GPU memory, and can be slow; local calls do not use Azure credits. Verify model and API availability before use.

## 3. Start the services

1. Start Docker Desktop and the dedicated AI PostgreSQL container. Apply migrations if not already done.
2. Start the AI API in Development from Visual Studio. The provided launch profile prints `http://localhost:57227` and `https://localhost:57225`. Restart it after changing secrets. Open `/health`; `Healthy` means the process responds, **not** that PostgreSQL, Azure or the ML model is ready.
3. Start the main API using its `https` profile, normally `https://localhost:7074`. It needs the main SQL Server and JWT configuration. Restart it after changing secrets. Open `https://localhost:7074/swagger`; trust the local development certificate only on your own machine if prompted.
4. In a separate PowerShell terminal:

```powershell
cd "E:\Visual Studio 2022 projects and Apps\Angular_CoreWebApp_Project\MultiPurposeEventSolution\App.Presentation"
npm start
```

Open `http://localhost:4200`. The Angular frontend is maintained in a separate repository; a backend-only clone does not include it. The reviewed `src\environments\environment.ts` points to `https://localhost:7074/api`; verify it against the main API's actual address and configure CORS for the Angular origin. Frontend configuration is public and must not contain secrets. If dependencies are missing, install them using the frontend's lockfile and its README. If a port is busy, choose a free port and update the corresponding frontend API URL, CORS origin or AI base URL rather than stopping unrelated processes.

## 4. Test the service contract

In the original PowerShell session from step 2, using its local `$serviceKey`:

```powershell
$headers = @{ "X-Api-Key" = $serviceKey }
Invoke-RestMethod "http://localhost:57227/health"
$body = @{ text = "The speakers were excellent." } | ConvertTo-Json
Invoke-RestMethod -Method Post "http://localhost:57227/api/ml/sentiment" -Headers $headers -ContentType "application/json" -Body $body
```

If the model has not been trained, the second request returns **409**, which is expected and is shown as `ModelNotTrained` in the summary. A 401 indicates mismatched service keys or incompatible AI auth mode; 429 means rate limit; connection failures mean the AI process is unreachable. These calls do not validate Azure credentials. Do not interpret health alone as an integration test.

### Run an isolated training test

From the AI repository root, run:

```powershell
.\scripts\Test-Ai.ps1 --filter 'FullyQualifiedName~SentimentTrainingTests'
```

This test sends the real admin training request to an in-process API, using a fake repository with 60 synthetic English examples. It verifies both keys, training metrics, predictions and model reload, plus insufficient-data failures. The model file is temporary and deleted afterward; neither the running AI API's model nor its database is changed. These repeated synthetic examples only verify the training pipeline, not accuracy on real-world or Hindi text.

## 5. Prepare a model with real, authorised data

The API's local sentiment trainer requires at least **30 analysed feedback rows with at least two different sentiment labels in its own PostgreSQL database**. It uses those rows to evaluate against a baseline and train the model. Main SQL Server comments alone do not satisfy this requirement. With consent, use an existing AI event and actual representative feedback and submit it to `POST /api/feedback`; that operation uses the configured chat provider and stores the analysed result. `seed.sql` creates a sample event after migrations, but the sample does not create 30 feedback rows. Avoid inventing labels or using confidential production comments for a public demonstration. Training data quality and language match matter, especially for Hindi; measure performance before making claims.

Once sufficient valid rows exist, use the same local session:

```powershell
$adminHeaders = @{ "X-Api-Key" = $serviceKey; "X-Admin-Key" = $adminKey }
Invoke-RestMethod -Method Post "http://localhost:57227/api/admin/ml/sentiment/train" -Headers $adminHeaders
Invoke-RestMethod -Method Post "http://localhost:57227/api/ml/sentiment" -Headers $headers -ContentType "application/json" -Body $body
```

Review the returned accuracy and majority-class baseline; they do not prove real-world accuracy. The trained model is stored on the AI server's local filesystem, and each server instance needs the model. A restart can load it only if the configured model file remains available. Do not use training data for which you lack permission.

## 6. Test from Angular

1. Sign in as an existing author in the main application. Create or select your own public creativity item, then add a small number of permitted comments/reactions using the public interface.
2. Open **मेरी रचनाएँ → दर्शक सारांश** for that item. The route is `/user/creativity/summary/<id>`. The main API uses your login JWT and only returns the summary for its owner.
3. Confirm reaction totals and comments. With a trained AI model and a reachable, correctly keyed AI service, the page displays the sentiment counts and labels. With no model, it displays the model-not-trained message; with an unavailable AI service it displays a warning while reaction data remains visible.
4. Test a non-owner account: it should not see the owner's summary. Use browser developer tools to check the main API's HTTP status without copying tokens or comment text into a public report. If SQL tables are missing, verify the approved upgrade scripts instead of resetting the database.

`requests.http` is an alternative API client for AI endpoints, not an Angular UI. Its default host is `http://localhost:5000`; change the host to the address printed by the actual AI process. It defaults to API-key authentication; configure request headers locally without committing real keys. Calls to AI `/api/feedback` or agents require a working configured chat provider; remote inference may incur charges.

## 7. Portfolio demo and evidence

Suggested title: **MultiPurposeEvent: AI-assisted creativity and event platform prototype**. Show `/questions` with public sources, an explicitly requested writing review, author-only sentiment, and public poetry recommendations. Explain the two databases, author check, server-side key and untrained/unavailable states. The questions flow uses bounded semantic retrieval; event RAG and event agents are separate API features. See [architecture and verification](ARCHITECTURE.md) for distinctions and evidence.

Before sharing publicly: remove identifying details and secrets from screenshots, use consented demo data, review all three repositories and their Git histories for credentials, and rotate exposed keys. The AI, main API and Angular frontend are separate repositories; changes must be reviewed, committed and pushed separately. Do not describe the prototype as production-ready or report unmeasured accuracy, latency or cost savings. Review the [portfolio guide](../PORTFOLIO.md) for a concise presentation and limitations.
