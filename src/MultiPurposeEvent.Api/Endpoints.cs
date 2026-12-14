using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using MediatR;
using MultiPurposeEvent.Application.Common;
using MultiPurposeEvent.Application.Features;

namespace MultiPurposeEvent.Api;

public sealed record FeedbackRequest(Guid EventId, Guid? UserId, string Text);
public sealed record AskRequest(string Question, Guid? EventId);
public sealed record AgentRequest(string Message, Guid? ConversationId);
public sealed record InteractionRequest(Guid UserId, Guid EventId, float Score);
public sealed record SentimentRequest(string Text);
public sealed record WritingReviewRequest(string Text);
public sealed record PublicQuestionRequest(string Question, List<QuestionSource> Sources);

public static class AiEndpoints
{
    public static void MapAiEndpoints(this IEndpointRouteBuilder app, string authMode)
    {
        var useJwt = authMode != "ApiKey";
        var api = app.MapGroup("/api");

        // Service-to-service authentication: callers send X-Api-Key. Fails closed outside Development.
        api.AddEndpointFilter(async (ctx, next) =>
        {
            var http = ctx.HttpContext;
            var config = http.RequestServices.GetRequiredService<IConfiguration>();
            if (useJwt)
            {
                if (IssuerIdentity.TryGetUserId(http.User, out _)) return await next(ctx);
                var isServiceRequest = authMode == "Hybrid" && HttpMethods.IsPost(http.Request.Method)
                    && (http.Request.Path.Equals(new PathString("/api/ml/sentiment"))
                        || http.Request.Path.Equals(new PathString("/api/sentiment/chat"))
                        || http.Request.Path.Equals(new PathString("/api/writing/review"))
                        || http.Request.Path.Equals(new PathString("/api/questions/answer")));
                var serviceKeys = config.GetSection("Auth:ApiKeys").Get<string[]>() ?? [];
                return isServiceRequest && SecretCompare.Matches(http.Request.Headers["X-Api-Key"], serviceKeys)
                    ? await next(ctx) : Results.Unauthorized();
            }

            var keys = config.GetSection("Auth:ApiKeys").Get<string[]>() ?? [];
            if (keys.Length == 0)
                return http.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment()
                    ? await next(ctx)
                    : Results.Problem(statusCode: 503, title: "API keys are not configured.");

            return SecretCompare.Matches(http.Request.Headers["X-Api-Key"], keys) ? await next(ctx) : Results.Unauthorized();
        });

        // ---------- Public AI endpoints (rate limited) ----------
        var ai = api.MapGroup("").RequireRateLimiting("ai").WithTags("AI");

        ai.MapGet("/me", (ClaimsPrincipal user) =>
            IssuerIdentity.TryGetUserId(user, out var userId) ? Results.Ok(new { userId }) : Results.Unauthorized());

        ai.MapPost("/feedback", async (FeedbackRequest r, ClaimsPrincipal user, ISender s, CancellationToken ct) =>
        {
            if (Validate.Text(r.Text, 2000, "text") is { } error) return error;
            var userId = IssuerIdentity.TryGetUserId(user, out var authenticatedId) ? authenticatedId : r.UserId;
            if (userId.HasValue && r.UserId.HasValue && r.UserId != userId) return Results.Forbid();
            return Results.Ok(await s.Send(new SubmitFeedbackCommand(r.EventId, userId, r.Text), ct));
        });

        ai.MapGet("/events/{eventId:guid}/feedback/summary", async (Guid eventId, ISender s, CancellationToken ct) =>
            Results.Ok(await s.Send(new GetFeedbackSummaryQuery(eventId), ct)));

        ai.MapPost("/events/{eventId:guid}/report", async (Guid eventId, ISender s, CancellationToken ct) =>
            Results.Ok(await s.Send(new GenerateEventReportQuery(eventId), ct)));

        ai.MapPost("/ask", async (AskRequest r, ISender s, CancellationToken ct) =>
            Validate.Text(r.Question, 1000, "question") ?? Results.Ok(await s.Send(new AskQuestionQuery(r.Question, r.EventId), ct)));

        ai.MapPost("/ask/stream", (AskRequest r, ISender s, CancellationToken ct) =>
            Validate.Text(r.Question, 1000, "question")
            ?? TypedResults.ServerSentEvents(s.CreateStream(new AskStreamQuery(r.Question, r.EventId), ct)));

        ai.MapPost("/agent/chat", async (AgentRequest r, ClaimsPrincipal user, ISender s, CancellationToken ct) =>
        {
            if (Validate.Text(r.Message, 1000, "message") is { } error) return error;

            Guid? userId = IssuerIdentity.TryGetUserId(user, out var id) ? id : null;
            return Results.Ok(await s.Send(new AgentChatCommand(r.Message, r.ConversationId, userId), ct));
        });

        ai.MapPost("/agent/sk-chat", async (AgentRequest r, ClaimsPrincipal user, ISender s, CancellationToken ct) =>
        {
            if (Validate.Text(r.Message, 1000, "message") is { } error) return error;
            Guid? userId = IssuerIdentity.TryGetUserId(user, out var id) ? id : null;
            return Results.Ok(await s.Send(new SkChatCommand(r.Message, r.ConversationId, userId), ct));
        });

        // Free, offline sentiment from the local ML.NET model (no LLM call, no cost).
        ai.MapPost("/ml/sentiment", async (SentimentRequest r, ISender s, CancellationToken ct) =>
            Validate.Text(r.Text, 2000, "text") ?? Results.Ok(await s.Send(new AnalyseSentimentLocalQuery(r.Text), ct)));

        ai.MapPost("/sentiment/chat", async (SentimentRequest r, ISender s, CancellationToken ct) =>
            Validate.Text(r.Text, 2000, "text") ?? Results.Ok(await s.Send(new AnalyseChatSentimentQuery(r.Text), ct)));

        ai.MapPost("/writing/review", async (WritingReviewRequest r, ISender s, CancellationToken ct) =>
            Validate.Text(r.Text, 20000, "text") ?? Results.Ok(await s.Send(new ReviewWritingCommand(r.Text), ct)));

        ai.MapPost("/questions/answer", async (PublicQuestionRequest r, ISender s, CancellationToken ct) =>
        {
            if (Validate.Text(r.Question, 1000, "question") is { } error) return error;
            if (r.Sources is null || r.Sources.Count > 50 || r.Sources.Any(source => source is null || source.Id <= 0 || string.IsNullOrWhiteSpace(source.Title) || source.Title.Length > 200 || string.IsNullOrWhiteSpace(source.Text) || source.Text.Length > 3000) || r.Sources.Select(source => source.Id).Distinct().Count() != r.Sources.Count)
                return Results.BadRequest("Invalid question sources.");
            return Results.Ok(await s.Send(new PublicQuestionCommand(r.Question, r.Sources), ct));
        });

        ai.MapGet("/users/{userId:guid}/recommendations", async (Guid userId, int? count, ClaimsPrincipal user, ISender s, CancellationToken ct) =>
        {
            if (IssuerIdentity.TryGetUserId(user, out var authenticatedId) && userId != authenticatedId) return Results.Forbid();
            return Results.Ok(await s.Send(new GetRecommendationsQuery(userId, count ?? 5), ct));
        });

        api.MapPost("/interactions", async (InteractionRequest r, ClaimsPrincipal user, ISender s, CancellationToken ct) =>
        {
            if (IssuerIdentity.TryGetUserId(user, out var authenticatedId) && r.UserId != authenticatedId) return Results.Forbid();
            await s.Send(new RecordInteractionCommand(r.UserId, r.EventId, r.Score), ct);
            return Results.NoContent();
        }).WithTags("AI");

        // ---------- Admin endpoints (X-Admin-Key header; replace with JWT roles in production) ----------
        var admin = api.MapGroup("/admin").WithTags("Admin");
        admin.AddEndpointFilter(async (ctx, next) =>
        {
            var config = ctx.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
            if (useJwt)
                return IssuerIdentity.IsAdmin(ctx.HttpContext.User) ? await next(ctx) : Results.Forbid();

            var expected = config["Admin:ApiKey"];
            var provided = ctx.HttpContext.Request.Headers["X-Admin-Key"].ToString();

            var ok = !string.IsNullOrEmpty(expected)
                && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(provided));

            return ok ? await next(ctx) : Results.Unauthorized();
        });

        admin.MapPost("/knowledge/{eventId:guid}/ingest", async (Guid eventId, ISender s, CancellationToken ct) =>
            Results.Ok(new { chunks = await s.Send(new IngestEventKnowledgeCommand(eventId), ct) }));

        admin.MapPost("/ml/sentiment/train", async (ISender s, CancellationToken ct) =>
            Results.Ok(await s.Send(new TrainSentimentModelCommand(), ct)));

        admin.MapPost("/recommender/train", async (ISender s, CancellationToken ct) =>
        {
            await s.Send(new TrainRecommenderCommand(), ct);
            return Results.Accepted();
        });
    }
}

internal static class Validate
{
    public static IResult? Text(string? value, int max, string field)
        => string.IsNullOrWhiteSpace(value) || value.Length > max
            ? Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [$"Required, maximum {max} characters."] })
            : null;
}
