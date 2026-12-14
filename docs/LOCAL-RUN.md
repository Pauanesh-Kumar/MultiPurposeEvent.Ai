# Run and test the API locally on Windows

These steps run the API from the repository root in PowerShell. They use a separate local PostgreSQL container on port 15439, so they do not modify an existing PostgreSQL service on port 5432. The database and keys below are for local development only. Do not expose this setup to the internet.

## Prerequisites

- .NET 11 SDK (`dotnet --version`) and Docker Desktop with the Linux engine running (`docker version`).
- For real AI calls: an Azure OpenAI endpoint, a chat deployment, an embedding deployment producing 1536-dimensional vectors, and an API key or a configured Azure identity. Requests to the model can incur charges. Never commit or share keys or tokens.
- Available ports 15439 and 5000. If either is in use, select an unused port and change every corresponding command below.

## 1. Start a dedicated database

Run this once; the named volume keeps the local database between container restarts:

```powershell
docker run -d --name mpe-ai-local-db -e POSTGRES_USER=mpe -e POSTGRES_PASSWORD=mpe_dev_password -e POSTGRES_DB=mpe_ai -p 127.0.0.1:15439:5432 -v mpe-ai-local-pgdata:/var/lib/postgresql/data pgvector/pgvector:pg17
docker exec mpe-ai-local-db pg_isready -h 127.0.0.1 -U mpe -d mpe_ai
```

Repeat `pg_isready` until the server accepts TCP connections. On later runs use `docker start mpe-ai-local-db` instead of creating it again. If the name already belongs to another container, inspect it first; do not remove an existing container or volume to work around a conflict.

## 2. Configure and start the API

In the first PowerShell terminal, from the repository root:

```powershell
$p = "src\MultiPurposeEvent.Api\MultiPurposeEvent.Api.csproj"
dotnet user-secrets init --project $p
# Replace these placeholders locally; use your actual Azure deployment names.
dotnet user-secrets set "Ai:Endpoint" "https://YOUR-RESOURCE.openai.azure.com/" --project $p
dotnet user-secrets set "Ai:ChatDeployment" "YOUR-CHAT-DEPLOYMENT" --project $p
dotnet user-secrets set "Ai:EmbeddingDeployment" "YOUR-EMBEDDING-DEPLOYMENT" --project $p
dotnet user-secrets set "Ai:ApiKey" "YOUR-AZURE-OPENAI-KEY" --project $p
dotnet user-secrets set "Auth:Mode" "ApiKey" --project $p
dotnet user-secrets set "Auth:ApiKeys:0" "YOUR-LOCAL-SERVICE-KEY" --project $p
dotnet user-secrets set "Admin:ApiKey" "YOUR-DIFFERENT-LOCAL-ADMIN-KEY" --project $p
$env:ConnectionStrings__Default = "Host=127.0.0.1;Port=15439;Database=mpe_ai;Username=mpe;Password=mpe_dev_password"
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:Database__AutoMigrate = "true"
dotnet run --project $p --no-launch-profile --urls http://127.0.0.1:5000
```

Choose long random values for the local service and admin keys; do not use the literal placeholders. `dotnet user-secrets init` may modify the project file to add a user-secrets ID. User secrets are local development storage, not a production secret manager. For Azure identity instead of an API key, remove `Ai:ApiKey` from user secrets and configure an appropriate credential and permissions.

Leave the terminal open. Auto-migration above is only for this new local database. For an existing `EnsureCreated` database, do not run it until you have a verified migration baseline and backup. Apply reviewed migrations separately for production.

In Development, opening the API root displays a landing page with links to `/health` and `/openapi/v1.json`. The Visual Studio launch profile uses `https://localhost:57225` and `http://localhost:57227`; the command above instead uses `http://127.0.0.1:5000`. Use the address printed by your running instance. This is a backend API, not a complete chat website, and the health check does not verify its dependencies.

### Running from Visual Studio

Environment variables set in a PowerShell terminal do not automatically apply to an already-running Visual Studio process. To make the dedicated local database connection available to Visual Studio's Development profile, configure it in user secrets instead:

```powershell
$p = "src\MultiPurposeEvent.Api\MultiPurposeEvent.Api.csproj"
dotnet user-secrets init --project $p
dotnet user-secrets set "ConnectionStrings:Default" "Host=127.0.0.1;Port=15439;Database=mpe_ai;Username=mpe;Password=mpe_dev_password" --project $p
```

Restart debugging after setting it. An environment variable such as `ConnectionStrings__Default` overrides user secrets; remove or correct any conflicting value in Visual Studio's launch profile or inherited environment. The database must be running and migrations applied before database-backed requests or cleanup run. For a new local database, apply them once using `dotnet ef database update` as shown in the README, with `ConnectionStrings__Default` set in that same terminal. Alternatively, temporarily set `Database__AutoMigrate=true` in the API process on the first run as shown above; do not use this shortcut for an existing unbaselined database.

## 3. Seed and test

In a second PowerShell terminal, from the repository root:

```powershell
Invoke-RestMethod http://127.0.0.1:5000/health
Get-Content seed.sql -Raw | docker exec -i mpe-ai-local-db psql -v ON_ERROR_STOP=1 -U mpe -d mpe_ai
$apiKey = Read-Host "Enter your local service key"
$headers = @{ "X-Api-Key" = $apiKey }
Invoke-RestMethod -Uri "http://127.0.0.1:5000/api/events/00000000-0000-0000-0000-000000000001/feedback/summary" -Headers $headers
```

The first command should return `Healthy`; the summary should show `count: 0` for a fresh database. Health only checks that the API is responding, not database or Azure connectivity; the summary also verifies the database. A missing or wrong service key returns 401. The summary does not call Azure OpenAI.

To test the real chat deployment, run the following with the same `$headers` after configuring valid Azure credentials and deployment names:

```powershell
$headers["Content-Type"] = "application/json"
$body = @{ message = "Hello! What can you help me with?" } | ConvertTo-Json
Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:5000/api/agent/chat" -Headers $headers -Body $body
```

Save the returned conversation ID and send it as `conversationId` in a later request to continue the conversation. To test RAG, first ingest the seeded event with the admin endpoint as shown in `src\MultiPurposeEvent.Api\requests.http`; this requires both the service key and admin key and a working embedding deployment. That file's default keys are placeholders: update them locally without committing real keys. In JWT mode, instead send a bearer token from the main application as described in the README; `requests.http` uses API-key mode by default.

## 4. Stop

Press Ctrl+C in the API terminal and run `docker stop mpe-ai-local-db` in another terminal. This stops only the database created above; its named volume remains available for the next run. Do not delete the volume if you need its data.

## Verification and troubleshooting

The API, migrations, sample seed, authenticated summary and unauthenticated 401 response were previously smoke-tested against an isolated PostgreSQL 17 pgvector database. That smoke test used placeholder Azure settings and did not verify real AI calls. For current automated test results and disposable database setup, see [verification](ARCHITECTURE.md#verification). To test while the API runs in `Debug` or `Release`, use `.\scripts\Test-Ai.ps1` from the repository root; it builds in the separate `Test` configuration.

- Port already in use: choose an unused port and update both the Docker mapping and the connection string or API URL.
- `password authentication failed` on port 5432: the API may be connecting to a different PostgreSQL instance. Start the dedicated container and configure port 15439 as described above; do not change the other server's credentials. If authentication fails on port 15439, credentials for an existing volume may differ from the example. Inspect your setup; do not delete the volume to reset it.
- 401: use the configured service key, or follow the README's JWT setup if `Auth:Mode` is `Jwt`.
- Azure authentication, deployment or network errors: check the resource endpoint, deployment names, credentials and access locally. Do not paste secrets into logs, issues or chat.
- A model-not-trained response from the local ML endpoint is expected until the sentiment model has been trained with sufficient analysed feedback.
