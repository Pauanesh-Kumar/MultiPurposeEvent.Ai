using Microsoft.Extensions.Logging;
using MultiPurposeEvent.Application;
using MultiPurposeEvent.Application.Common;
using MultiPurposeEvent.Infrastructure;
using MultiPurposeEvent.Mcp;

// Two ways to run the same tools:
//   dotnet run --project src/MultiPurposeEvent.Mcp -- --stdio   local, one client (Claude Desktop, VS Code)
//   dotnet run --project src/MultiPurposeEvent.Mcp              HTTP (Streamable HTTP) at /mcp, many clients, API key required
if (args.Contains("--stdio"))
{
    var host = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
    {
        Args = args,
        ContentRootPath = AppContext.BaseDirectory   // find appsettings.json no matter where the client starts us
    });

    // stdout belongs to the protocol: all logs must go to stderr.
    host.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
    host.Services.AddApplication().AddInfrastructure(host.Configuration);
    host.Services.AddMcpServer().WithStdioServerTransport().WithTools<EventMcpTools>();

    await host.Build().RunAsync();
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddApplication().AddInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks();
builder.Services.AddMcpServer()
    .WithHttpTransport(o => o.Stateless = true)   // no server-to-client calls needed, so stateless scales best
    .WithTools<EventMcpTools>();

var app = builder.Build();

// Fail closed: /mcp requires an API key from Mcp:ApiKeys.
app.UseWhen(c => c.Request.Path.StartsWithSegments("/mcp"), branch => branch.Use(async (ctx, next) =>
{
    var keys = ctx.RequestServices.GetRequiredService<IConfiguration>().GetSection("Mcp:ApiKeys").Get<string[]>() ?? [];
    if (!SecretCompare.Matches(ctx.Request.Headers["X-Api-Key"], keys))
    {
        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }
    await next();
}));

app.MapHealthChecks("/health");
app.MapMcp("/mcp");
app.Run();
