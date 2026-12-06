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
if (authMode != "ApiKey" && authMode != "Jwt")
    throw new InvalidOperationException("Auth:Mode must be ApiKey or Jwt.");
if (authMode == "Jwt")
{
    var secret = app.Configuration["Jwt:Secret"];
    if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32 ||
        string.IsNullOrWhiteSpace(app.Configuration["Jwt:Issuer"]) || string.IsNullOrWhiteSpace(app.Configuration["Jwt:Audience"]))
        throw new InvalidOperationException("Jwt:Secret (at least 32 UTF-8 bytes), Jwt:Issuer and Jwt:Audience are required.");
}

app.UseExceptionHandler();
app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();

if (app.Environment.IsDevelopment()) app.MapOpenApi();

// Automatic migration is opt-in. Production deployments should apply reviewed migrations separately.
if (app.Configuration.GetValue<bool>("Database:AutoMigrate"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

app.MapHealthChecks("/health");
app.MapAiEndpoints(authMode == "Jwt");

app.Run();

public partial class Program;
