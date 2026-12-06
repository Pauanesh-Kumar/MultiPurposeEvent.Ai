using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Client;
using MultiPurposeEvent.Application.Abstractions;

namespace MultiPurposeEvent.Infrastructure.Ai;

public sealed class ExternalMcpOptions
{
    public List<ExternalMcpServer> Servers { get; set; } = [];
}

public sealed class ExternalMcpServer
{
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public string? ApiKey { get; set; }
    /// <summary>Deny by default: a server with an empty allowlist contributes no tools.</summary>
    public List<string> AllowedTools { get; set; } = [];
}

/// <summary>
/// MCP client side: lets our agent use tools from OTHER MCP servers, but only the ones we explicitly allow.
/// Tool names and descriptions from outside are untrusted input (prompt injection), so connect only to servers you trust.
/// </summary>
public sealed class McpToolProvider(
    IOptions<ExternalMcpOptions> options,
    ILogger<McpToolProvider> log,
    ILoggerFactory loggerFactory) : IExternalToolProvider, IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<McpClient> _clients = [];
    private IReadOnlyList<AITool>? _tools;

    public async Task<IReadOnlyList<AITool>> GetToolsAsync(CancellationToken ct)
    {
        if (_tools is not null) return _tools;

        await _gate.WaitAsync(ct);
        try
        {
            if (_tools is not null) return _tools;

            var all = new List<AITool>();
            foreach (var server in options.Value.Servers.Where(s => s.AllowedTools.Count > 0 && Uri.IsWellFormedUriString(s.Url, UriKind.Absolute)))
            {
                try
                {
                    var transport = new HttpClientTransport(new HttpClientTransportOptions
                    {
                        Endpoint = new Uri(server.Url),
                        Name = server.Name,
                        ConnectionTimeout = TimeSpan.FromSeconds(10),
                        AdditionalHeaders = string.IsNullOrEmpty(server.ApiKey)
                            ? null
                            : new Dictionary<string, string> { ["X-Api-Key"] = server.ApiKey }
                    }, loggerFactory);

                    var client = await McpClient.CreateAsync(transport, loggerFactory: loggerFactory, cancellationToken: ct);
                    _clients.Add(client);

                    var offered = await client.ListToolsAsync(cancellationToken: ct);
                    all.AddRange(offered.Where(t => server.AllowedTools.Contains(t.Name, StringComparer.OrdinalIgnoreCase)));
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    log.LogWarning(ex, "External MCP server {Server} is unavailable; skipping it.", server.Name);
                }
            }

            _tools = all;
            return all;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var c in _clients) await c.DisposeAsync();
        _gate.Dispose();
    }
}
