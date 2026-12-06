# MCP (Model Context Protocol) Guide

## Definition
MCP is an open protocol that lets an AI client (Claude, VS Code, your own agent) discover and call tools on a server in a standard way.
A server **exposes** tools; a client **consumes** them.

## Problem
Every AI app used to need custom glue code per tool. Letting an agent call outside tools also creates risk: a tool can change data,
and tool descriptions are text the model reads, which makes them a prompt-injection path.

## Task
Expose this service to any MCP client, and let our own agent use outside MCP tools, without losing control.

## Explanation (what this solution does)

| Side | What | Where |
|---|---|---|
| Server | 5 read-only tools: `search_events`, `get_event_details`, `get_feedback_summary`, `ask_event_question`, `classify_sentiment_local` | `src/MultiPurposeEvent.Mcp` |
| Client | Our agent can use tools from other MCP servers, only if allow-listed | `McpToolProvider`, config `ExternalMcp` |

Using MCP wisely means these rules, all implemented:
1. **Read-only by default.** No admin, training, ingestion or write tools are exposed. Those stay on the REST API behind two keys.
2. **Few, typed, validated tools.** Length limits, clamped numbers, clear descriptions.
3. **Authenticated.** HTTP requires `X-Api-Key` and fails closed; stdio runs as your own local process.
4. **Deny by default on the client side.** A server with an empty `AllowedTools` list contributes nothing.
5. **Treat outside tools as untrusted.** Connect only to servers you trust; their names and descriptions are model input.
6. **Reuse, do not duplicate.** MCP tools call the same Mediator handlers as REST.
7. **Right transport.** stdio for one local user; Streamable HTTP (stateless) for shared, scalable use.
8. **Cost awareness.** `ask_event_question` calls an LLM, so it is rate-limited by your gateway and marked non-idempotent.

## Solution (run it)

```powershell
# HTTP server (many clients)
dotnet user-secrets set "Mcp:ApiKeys:0" "choose-a-long-random-key" --project src/MultiPurposeEvent.Mcp
dotnet run --project src/MultiPurposeEvent.Mcp --urls http://localhost:5100

# Inspect it with the official MCP Inspector
npx @modelcontextprotocol/inspector
#   Transport: Streamable HTTP, URL: http://localhost:5100/mcp, header X-Api-Key: <your key>

# stdio server (local single client)
dotnet run --project src/MultiPurposeEvent.Mcp -- --stdio
```

## Use case

**VS Code / GitHub Copilot:** use `.vscode/mcp.json` from this repository, then ask "find tech events and summarise feedback".

**Claude Desktop (stdio):** add to `claude_desktop_config.json`:
```json
{
  "mcpServers": {
    "multipurpose-event": {
      "command": "dotnet",
      "args": ["run", "--project", "C:\\path\\to\\MultiPurposeEvent.Ai\\src\\MultiPurposeEvent.Mcp", "--", "--stdio"]
    }
  }
}
```
Secrets (database, Azure OpenAI) come from `dotnet user-secrets` or environment variables, never from this file.

**Let our agent use another MCP server** (`appsettings.json` of the Api):
```json
"ExternalMcp": {
  "Servers": [
    { "Name": "weather", "Url": "https://weather.example.com/mcp", "ApiKey": "", "AllowedTools": ["get_forecast"] }
  ]
}
```
Only `get_forecast` reaches the agent; every other tool on that server is ignored.

## Code example (a tool)
```csharp
[McpServerToolType]
public sealed class EventMcpTools(ISender sender, IEventCatalog events)
{
    [McpServerTool(Name = "get_feedback_summary", ReadOnly = true, Idempotent = true, Destructive = false)]
    [Description("Sentiment statistics for an event.")]
    public Task<FeedbackStats> GetFeedbackSummary([Description("Event id")] Guid eventId, CancellationToken ct = default)
        => sender.Send(new GetFeedbackSummaryQuery(eventId), ct);
}
```

## Troubleshooting
- Nothing shows in the client: in stdio mode all logs must go to stderr (already configured); anything on stdout breaks the protocol.
- 401: missing or wrong `X-Api-Key`, or `Mcp:ApiKeys` is empty (the server fails closed).
- "model not trained" from `classify_sentiment_local`: run the admin train endpoint on the REST API first.
