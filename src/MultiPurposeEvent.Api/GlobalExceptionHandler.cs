using System.ClientModel;
using Microsoft.AspNetCore.Diagnostics;
using MultiPurposeEvent.Application.Abstractions;

namespace MultiPurposeEvent.Api;

public sealed class GlobalExceptionHandler(IProblemDetailsService problems, ILogger<GlobalExceptionHandler> log)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        var (status, title) = ex switch
        {
            NotFoundException => (StatusCodes.Status404NotFound, "Not found"),
            InvalidOperationException => (StatusCodes.Status409Conflict, "Operation not allowed"),
            ClientResultException or AiResponseException => (StatusCodes.Status502BadGateway, "AI provider error"),
            OperationCanceledException => (499, "Client closed request"),
            _ => (StatusCodes.Status500InternalServerError, "Unexpected error")
        };

        if (status >= 500) log.LogError(ex, "Request failed");

        ctx.Response.StatusCode = status;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = ctx,
            ProblemDetails =
            {
                Status = status,
                Title = title,
                Detail = status is 404 or 409 ? ex.Message : null   // never leak internals on 5xx
            }
        });
    }
}
