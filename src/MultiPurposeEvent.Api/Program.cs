using System.Threading.RateLimiting;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.EntityFrameworkCore;
using MultiPurposeEvent.Api;
using MultiPurposeEvent.Application;
using MultiPurposeEvent.Infrastructure;
using MultiPurposeEvent.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddHealthChecks();

var authMode = "ApiKey";
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    var secret = builder.Configuration["Jwt:Secret"];
    if (authMode == "ApiKey")
        options.Events.OnMessageReceived = context => { context.NoResult(); return Task.CompletedTask; };
    options.MapInboundClaims = false;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidateAudience = true,
        ValidAudience = builder.Configuration["Jwt:Audience"],
        ValidateLifetime = true,
        RequireExpirationTime = true,
        ClockSkew = TimeSpan.Zero,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = string.IsNullOrWhiteSpace(secret) ? null : new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256]
    };
});

builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [])
    .AllowAnyHeader()
    .AllowAnyMethod()));

// AI calls cost money: limit each client IP (address) to 20 requests per minute.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("ai", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
authMode = app.Configuration["Auth:Mode"] ?? "ApiKey";
if (authMode != "ApiKey" && authMode != "Jwt" && authMode != "Hybrid")
    throw new InvalidOperationException("Auth:Mode must be ApiKey, Jwt or Hybrid.");
if (authMode == "Jwt" || authMode == "Hybrid")
{
    var secret = app.Configuration["Jwt:Secret"];
    if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32 ||
        string.IsNullOrWhiteSpace(app.Configuration["Jwt:Issuer"]) || string.IsNullOrWhiteSpace(app.Configuration["Jwt:Audience"]))
        throw new InvalidOperationException("Jwt:Secret (at least 32 UTF-8 bytes), Jwt:Issuer and Jwt:Audience are required.");
}
if (authMode == "Hybrid" && !(app.Configuration.GetSection("Auth:ApiKeys").Get<string[]>() ?? []).Any(key => !string.IsNullOrWhiteSpace(key)))
    throw new InvalidOperationException("Hybrid mode requires at least one Auth:ApiKeys service key.");

app.UseExceptionHandler();
app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapGet("/", () => Results.Content("""
        <!doctype html>
        <html lang="en">
        <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>MultiPurposeEvent.Ai API</title>
        </head>
        <body>
            <main>
                <h1>MultiPurposeEvent.Ai API</h1>
                <p>The API is running in Development mode. This project is a backend API, not a chat website.</p>
                <ul>
                    <li><a href="/health">Health status</a> (does not check database or AI connectivity)</li>
                    <li><a href="/openapi/v1.json">OpenAPI specification</a></li>
                </ul>
                <p>To test API operations, use <code>src\MultiPurposeEvent.Api\requests.http</code> and configure authentication and an AI provider first. See <code>docs\MULTIPURPOSE-INTEGRATION.md</code> for local provider setup.</p>
            </main>
        </body>
        </html>
        """, "text/html; charset=utf-8"));
}

// Automatic migration is opt-in. Production deployments should apply reviewed migrations separately.
if (app.Configuration.GetValue<bool>("Database:AutoMigrate"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

app.MapHealthChecks("/health");
app.MapAiEndpoints(authMode);

app.Run();

public partial class Program;
