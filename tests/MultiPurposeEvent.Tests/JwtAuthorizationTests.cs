using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Infrastructure.Ai;
using Xunit;

namespace MultiPurposeEvent.Tests;

public sealed class JwtAuthorizationTests : IClassFixture<JwtAuthorizationTests.ApiFactory>
{
    private readonly ApiFactory _factory;

    public JwtAuthorizationTests(ApiFactory factory) => _factory = factory;

    public sealed class ApiFactory : WebApplicationFactory<Program>
    {
        public string Secret { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:Mode"] = "Jwt",
                ["Jwt:Secret"] = Secret,
                ["Jwt:Issuer"] = "test-issuer",
                ["Jwt:Audience"] = "test-audience",
                ["Ai:Endpoint"] = "https://example.openai.azure.com/",
                ["Ai:ChatDeployment"] = "test-chat",
                ["Ai:EmbeddingDeployment"] = "test-embedding",
                ["Database:AutoMigrate"] = "false"
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEventCatalog>();
                services.AddScoped<IEventCatalog>(_ => new FakeCatalog(null));
            });
        }

        public string Token(string userId = "1", string isAdmin = "False", string issuer = "test-issuer", string audience = "test-audience", bool expired = false, string? secret = null)
        {
            var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret ?? Secret)), SecurityAlgorithms.HmacSha256);
            var descriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity([new Claim(ClaimTypes.Name, "test"), new Claim(ClaimTypes.Email, "test@example.test"),
                    new Claim("UserId", userId), new Claim("IsAdmin", isAdmin)]),
                Issuer = issuer,
                Audience = audience,
                Expires = DateTime.UtcNow.AddMinutes(expired ? -5 : 5),
                SigningCredentials = credentials
            };
            if (expired) descriptor.IssuedAt = DateTime.UtcNow.AddMinutes(-10);
            var handler = new JwtSecurityTokenHandler { SetDefaultTimesOnTokenCreation = false };
            return handler.WriteToken(handler.CreateToken(descriptor));
        }
    }

    private HttpClient Client(string? token = null)
    {
        var client = _factory.CreateClient();
        if (token is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    [Fact]
    public async Task ValidIssuerToken_ExposesStableMappedUserId()
    {
        using var client = Client(_factory.Token(userId: "123"));
        var first = await client.GetAsync("/api/me");
        var second = await client.GetAsync("/api/me");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await second.Content.ReadAsStringAsync());
        Assert.Contains("b3c4d5e6-71fa-8a11-bc00-00000000007b", await first.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task MissingToken_IsUnauthorized()
    {
        using var client = Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task DevelopmentRoot_ShowsApiLandingPageAndOpenApi()
    {
        using var factory = _factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("backend API, not a chat website", html);
        Assert.Contains("href=\"/health\"", html);
        Assert.Contains("href=\"/openapi/v1.json\"", html);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/openapi/v1.json")).StatusCode);
    }

    [Fact]
    public async Task ProductionRoot_DoesNotExposeDevelopmentLandingPage()
    {
        using var client = Client();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/openapi/v1.json")).StatusCode);
    }

    [Theory]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("expiry")]
    [InlineData("signature")]
    [InlineData("identity")]
    public async Task InvalidToken_IsUnauthorized(string failure)
    {
        var token = failure switch
        {
            "issuer" => _factory.Token(issuer: "other"),
            "audience" => _factory.Token(audience: "other"),
            "expiry" => _factory.Token(expired: true),
            "signature" => _factory.Token(secret: Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))),
            _ => _factory.Token(userId: "invalid")
        };
        using var client = Client(token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task NonAdmin_CannotInvokeAdminOperation()
    {
        using var client = Client(_factory.Token());
        var response = await client.PostAsync("/api/admin/recommender/train", null);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AdminClaim_CanReachAdminHandler()
    {
        using var client = Client(_factory.Token(isAdmin: "True"));
        var response = await client.PostAsync($"/api/admin/knowledge/{Guid.NewGuid()}/ingest", null);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task AuthenticatedUser_CannotAccessAnotherUsersRecommendationsOrInteractions()
    {
        using var client = Client(_factory.Token());
        var other = Guid.Parse("b3c4d5e6-71fa-8a11-bc00-000000000002");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/users/{other}/recommendations")).StatusCode);
        var response = await client.PostAsJsonAsync("/api/interactions", new { userId = other, eventId = Guid.NewGuid(), score = 1 });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        response = await client.PostAsJsonAsync("/api/feedback", new { userId = other, eventId = Guid.NewGuid(), text = "feedback" });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ApiKeyMode_DoesNotRequireJwtConfiguration()
    {
        using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:Mode"] = "ApiKey",
                ["Auth:ApiKeys:0"] = "integration-test-key",
                ["Jwt:Secret"] = null
            })));
        using var client = factory.CreateClient();
        var path = $"/api/events/{Guid.NewGuid()}/feedback/summary";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
        client.DefaultRequestHeaders.Add("X-Api-Key", "integration-test-key");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
    }

    }
