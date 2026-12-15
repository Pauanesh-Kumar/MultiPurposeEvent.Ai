# Testing, expected results and troubleshooting

Use this guide after following [local integration setup](MULTIPURPOSE-INTEGRATION.md). It distinguishes examples of expected behavior from results actually measured during the documentation review. Do not copy real credentials, tokens, private drafts or user data into reports.

## 1. What to check first

| Component | Typical local address | Check | What the check proves |
|---|---|---|---|
| AI PostgreSQL | `127.0.0.1:15439` | `docker exec mpe-ai-local-db pg_isready -h 127.0.0.1 -U mpe -d mpe_ai` | This named container accepts connections; the API still needs the matching credentials and migrations. |
| AI API | `http://localhost:57227` | Open `/health` | The process responds; it does not verify PostgreSQL or the model provider. |
| Main API | `https://localhost:7074` | Open `/swagger` in Development | Swagger is reachable; this alone does not verify SQL Server or AI. |
| Angular | `http://localhost:4200` | Open `/questions` | The frontend can load; an actual answer requires the other services and a configured provider. |

Use the addresses actually printed by your processes. For a database-backed AI check, see the authenticated event summary in [LOCAL-RUN.md](LOCAL-RUN.md#3-seed-and-test). Do not seed an existing database without first reviewing the seed script and confirming the target.

## 2. Run automated tests

### AI service

PostgreSQL tests use `MPE_TEST_POSTGRES` and **apply migrations and write/delete data**. Provision a new, dedicated disposable PostgreSQL database on a pgvector-enabled server; do not use the development container's `mpe_ai` database or any shared/production database. The test user must have permission to create the vector extension. The collection applies migrations automatically.

```powershell
# AI repository root; replace the placeholder locally with the disposable test DB connection.
$env:MPE_TEST_POSTGRES = '<dedicated test database connection string>'
.\scripts\Test-Ai.ps1
Remove-Item Env:MPE_TEST_POSTGRES
```

Without the environment variable, database-dependent tests are reported as skipped; this is not a full database test run. To isolate retrieval tests against a fresh database:

```powershell
.\scripts\Test-Ai.ps1 --filter 'FullyQualifiedName~QuestionSourceRetrieverTests'
```

Set `MPE_TEST_POSTGRES` in that same shell first. The script uses the `Test` configuration, separate from a running `Debug` or `Release` API; do not run the API itself from `Test` at the same time. It builds the test project and its dependencies, not every solution project. For sentiment training pipeline tests with synthetic data, use:

```powershell
.\scripts\Test-Ai.ps1 --filter 'FullyQualifiedName~SentimentTrainingTests'
```

The synthetic training test uses a temporary model and fake data. It does not train the running service's model or establish real-world model accuracy.

### Main API

```powershell
# Main repository root
dotnet test App.Infrastructure.Tests\App.Infrastructure.Tests.csproj -c Release
```

These tests cover repository, controller and other behaviors using the test project's configured dependencies. Passing tests do not automatically verify a live SQL Server or a live AI provider. A running main API may lock its build outputs on Windows; use a different project build configuration if necessary.

### Angular

```powershell
# Angular repository root; requires installed dependencies and Chrome
npm test -- --watch=false --browsers=ChromeHeadless --include='src/app/Public/Questions/questions.component.spec.ts' --include='src/app/Public/Home/creativity-recommendations.component.spec.ts' --include='src/app/User/Creativity/summary/creativity-summary.component.spec.ts' --include='src/app/User/Creativity/writing-review/writing-review.component.spec.ts'
npm run build
```

For the complete frontend suite, use `npm test -- --watch=false --browsers=ChromeHeadless` without the `--include` filters. Install missing frontend dependencies as described in the Angular repository. The focused component tests use mocks; run the live workflow separately.

## 3. Historical verification results

These results were recorded on 2026-12-14 for the local code at that time. They are not automatically refreshed as code, dependencies or configuration change.

| Verification | Observed result | Scope |
|---|---|---|
| AI suite | 61 passed, 0 skipped | Fresh disposable PostgreSQL 17 pgvector database; migrations applied by the test fixture. Fake providers in tests. |
| AI retrieval tests alone | 4 passed | Separate fresh test database; validates the retrieval test collection can initialize independently. |
| Main API test project | 89 passed, 0 skipped | Test project; an existing nullability warning was reported. |
| Angular selected tests | 8 passed | Question, recommendations, summary and writing review components, with mocks. |
| Angular build | Succeeded | Initial bundle and one stylesheet exceeded warning budgets. |
| Process checks | Angular `/questions` and AI `/` returned HTTP 200 | Availability only; not a live inference or full end-to-end result. |

## 4. Manual demonstration and expected outputs

The examples in this section describe expected structure and behavior, **not captured live results**. Model-generated text, available sources, counts, timing and statuses vary with your data and configuration.

### Public question

1. Open Angular `/questions` and submit a non-sensitive question. A chat provider and a compatible 1,536-dimensional embedding model must be configured; the AI PostgreSQL database must be available.
2. The main API receives `POST /api/public-questions` with a body such as `{"question":"Which recent public works discuss nature?"}`.
3. Expect an answer and zero or more links to recent matching public works. A zero-source answer may use general model knowledge. Check citations and content independently; do not assume every retrieved source is cited.
4. A changed or newly private candidate during processing can produce 409; retry after verifying data. A busy service can produce 429, and configuration/provider failures can produce 503.

For applicable successful JSON responses, the main API wraps controller data. This **illustrative** example shows the question response shape, not a measured answer:

```json
{
  "Success": true,
  "Data": {
	"answer": "Illustrative answer referring to a public work [7].",
	"sources": [{ "id": 7, "title": "Example public work", "type": "Poetry", "category": null }]
  },
  "Message": "Request completed successfully"
}
```

The AI service's internal `/api/questions/answer` instead returns `answer` and `sourceIds`; it does not return the main API's `sources` metadata or response envelope. Numeric IDs and titles in the example are synthetic.

### Writing review

Sign in, open a create/edit screen, enter a non-sensitive draft and select **AI से सुझाव लें**. Expect suggestions shown separately from the original text. Main API `POST /api/writing-assistant/review` takes `{"text":"Example draft"}` and, on success, its wrapped `Data` has a `suggestion` string. The provider receives the draft. A missing login or unavailable provider should not be treated as a successful review.

### Author feedback

Sign in as the creator and open `/user/creativity/summary/<id>`. Expect totals and reaction-based sentiment from main application data, plus AI comment sentiment when configured and available. AI statuses include `Available`, `NotConfigured`, `ModelNotTrained`, `RateLimited` and `Unavailable`. ML.NET mode requires a trained model; chat mode requires a working provider. The main API returns 404 if the summary is not available for that author. Reaction-based and comment-based sentiment are different measurements.

### Poetry recommendations

On the public feed, inspect **आपके लिए कविताएँ**. A `recent` response means recent public poems are being used; `similar` means the model found a positive similarity score based on this browser's positive reactions. `modelStatus` may be `initializing`, `ready` or `unavailable`. React to a permitted public poem and refresh the recommendations; the result depends on the available poems and the model snapshot, so `similar` is not guaranteed. This feature is served by the main API, not the AI event recommender.

### Event agents

Use `src\MultiPurposeEvent.Api\requests.http` with the actual AI address and locally configured credentials; never commit them. An agent response includes `conversationId`, `reply` and `toolsUsed`. Use the returned ID on the next request to continue the same conversation. In JWT mode, conversation history belongs to that authenticated user. See [LOCAL-RUN.md](LOCAL-RUN.md#3-seed-and-test) and [architecture](ARCHITECTURE.md#data-identity-and-security).

## 5. Diagnose common problems

| Symptom | Check |
|---|---|
| PostgreSQL `28P01` authentication failure | Confirm the AI connection points to the intended host/port and existing container credentials. Another service may own port 5432. Do not delete the volume to reset it. |
| HTTP 401 | Check the user's login/token for authenticated main API routes, or the AI service key and auth mode for server-to-server calls. Never publish credentials. |
| HTTP 404 for feedback summary | Verify the creativity ID and that the signed-in user owns it. |
| HTTP 409 | Check context: source data may have changed during questions, an AI conversation may have a conflicting update, or ML.NET sentiment may be untrained. |
| HTTP 429 | Rate limit reached; wait and retry appropriately. |
| HTTP 502 or 503 | Inspect the relevant main API and AI logs for invalid upstream response, configuration, network, provider or timeout issues. Avoid sharing sensitive logs. |
| Browser CORS error | Compare Angular origin, main API CORS configuration and actual API address. CORS is not a replacement for authorization. |
| AI `/health` succeeds but inference fails | Check provider credentials, deployment names, model availability, network and database separately; health is not a dependency readiness probe. |
| Windows DLL copy failure | A running process may use the same build configuration. Use the AI test script's `Test` configuration or stop only your own relevant process before rebuilding that configuration. |
