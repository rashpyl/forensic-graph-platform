using ForensicGraph.Application.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace ForensicGraph.Api.Extensions;

/// <summary>
/// Global exception handler that maps unhandled exceptions to RFC 7807
/// ProblemDetails responses. Domain-signalled errors map to intent-preserving
/// HTTP status codes:
/// <list type="bullet">
///   <item><see cref="NotFoundException"/> → 404</item>
///   <item><see cref="ConflictException"/> → 409</item>
///   <item>a foreign-key or unique violation from PostgreSQL → 409: two requests changed
///   the same data at once (for example the last event of a location was deleted while
///   another event was being attached to it); repeating the request succeeds</item>
///   <item><see cref="ValidationFailedException"/> → 400</item>
///   <item><see cref="UnauthorizedAccessException"/> → 401</item>
///   <item><see cref="QueryTimeoutException"/> → 503: the query was too expensive, a smaller one will succeed</item>
///   <item>anything else → 500</item>
/// </list>
/// Stack traces are only emitted for 500s in Development.
/// </summary>
internal sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    IHostEnvironment environment,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    internal const string ConcurrentWriteMessage = "The data was changed at the same time, please try again.";

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (status, title, type) = Map(exception);

        if (status == StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Unhandled exception while processing {Method} {Path}",
                httpContext.Request.Method, httpContext.Request.Path);
        }
        else if (ConcurrentWriteViolation(exception) is { } violation)
        {
            logger.LogWarning(
                "Concurrent write on {Method} {Path}: PostgreSQL {SqlState} on {Constraint} → 409",
                httpContext.Request.Method,
                httpContext.Request.Path,
                violation.SqlState,
                violation.ConstraintName);
        }
        else
        {
            logger.LogInformation(
                "Handled {Exception} on {Method} {Path} → {Status}",
                exception.GetType().Name,
                httpContext.Request.Method,
                httpContext.Request.Path,
                status);
        }

        httpContext.Response.StatusCode = status;

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Type = type,
            Instance = httpContext.Request.Path,
        };

        if (status == StatusCodes.Status500InternalServerError)
        {
            if (environment.IsDevelopment())
            {
                problem.Detail = exception.ToString();
            }
        }
        else
        {
            problem.Detail = ConcurrentWriteViolation(exception) is null ? exception.Message : ConcurrentWriteMessage;
        }

        if (exception is ValidationFailedException validation)
        {
            problem.Extensions["errors"] = validation.Errors;
        }

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    private static (int Status, string Title, string Type) Map(Exception exception) => exception switch
    {
        NotFoundException => (
            StatusCodes.Status404NotFound,
            "Resource not found.",
            "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.4"),
        ValidationFailedException => (
            StatusCodes.Status400BadRequest,
            "One or more validation errors occurred.",
            "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.1"),
        UnauthorizedAccessException => (
            StatusCodes.Status401Unauthorized,
            "Authentication is required.",
            "https://datatracker.ietf.org/doc/html/rfc7235#section-3.1"),
        QueryTimeoutException => (
            StatusCodes.Status503ServiceUnavailable,
            "The query took too long.",
            "https://datatracker.ietf.org/doc/html/rfc7231#section-6.6.4"),
        _ when exception is ConflictException || ConcurrentWriteViolation(exception) is not null => (
            StatusCodes.Status409Conflict,
            "Request conflicts with the current state.",
            "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.8"),
        _ => (
            StatusCodes.Status500InternalServerError,
            "An unexpected error occurred.",
            "https://datatracker.ietf.org/doc/html/rfc7231#section-6.6.1"),
    };

    /// <summary>
    /// The PostgreSQL error behind a failed save if it is a foreign-key or unique
    /// violation. Services check these rules before saving, so the database only
    /// reports them when another request changed the same rows in between.
    /// </summary>
    private static PostgresException? ConcurrentWriteViolation(Exception exception) =>
        exception is DbUpdateException
        {
            InnerException: PostgresException
            {
                SqlState: PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.UniqueViolation,
            } postgres,
        }
            ? postgres
            : null;
}
