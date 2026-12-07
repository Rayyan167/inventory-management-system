using Inventory.Api.Exceptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Inventory.Api.Middleware;

/// <summary>
/// Catches exceptions thrown anywhere later in the pipeline (controllers, services, EF Core)
/// and turns them into a consistent ProblemDetails JSON response (RFC 9457).
/// Registered first in Program.cs so it wraps everything else.
///
///   AppException                         -> its own status code (400 / 404 / 409) and message
///   DbUpdateConcurrencyException         -> 409 (someone else changed the same product at the same time)
///   PostgreSQL constraint violations     -> 409 (unique SKU, foreign key, check constraint)
///   anything else                        -> 500 with a generic message (details only in the log)
/// </summary>
public class ExceptionHandlingMiddleware
{
    // PostgreSQL error codes (SQLSTATE) we translate into friendly 409 responses.
    private const string UniqueViolation = "23505";
    private const string ForeignKeyViolation = "23503";
    private const string CheckViolation = "23514";

    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (AppException ex)
        {
            await WriteProblemAsync(context, ex.StatusCode, ex.Message);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // Only reached when StockService has already retried and still lost the race,
            // or when an edit (PUT) collides with a stock change on the same product.
            _logger.LogWarning(ex, "Concurrency conflict on {Method} {Path}", context.Request.Method, context.Request.Path);
            await WriteProblemAsync(context, StatusCodes.Status409Conflict,
                "This product was changed by another request at the same time. Please reload and try again.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException postgresException
                                          && IsConstraintViolation(postgresException.SqlState))
        {
            // Our services check these rules first, so this only happens in a race
            // (e.g. two requests creating the same SKU at the same moment). The database is the final judge.
            _logger.LogWarning(ex, "Database constraint {Constraint} violated", postgresException.ConstraintName);
            await WriteProblemAsync(context, StatusCodes.Status409Conflict, ConstraintMessage(postgresException));
        }
        catch (Exception ex)
        {
            // Unexpected error: log everything for the developer, but never send stack traces
            // or SQL details to the client.
            _logger.LogError(ex, "Unhandled exception while processing {Method} {Path}",
                context.Request.Method, context.Request.Path);
            await WriteProblemAsync(context, StatusCodes.Status500InternalServerError,
                "An unexpected error occurred. Please try again later.");
        }
    }

    private static bool IsConstraintViolation(string sqlState)
    {
        return sqlState is UniqueViolation or ForeignKeyViolation or CheckViolation;
    }

    private static string ConstraintMessage(PostgresException exception)
    {
        return exception.SqlState switch
        {
            UniqueViolation => "A record with the same unique value (for example the SKU or category name) already exists.",
            ForeignKeyViolation => "This record is still referenced by other data, or refers to data that does not exist.",
            _ => "The change was rejected because it would break a data rule (for example negative stock)."
        };
    }

    private static async Task WriteProblemAsync(HttpContext context, int statusCode, string detail)
    {
        if (context.Response.HasStarted)
        {
            // Too late to change the status code; nothing sensible we can do.
            return;
        }

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = ReasonPhrases.GetReasonPhrase(statusCode), // e.g. "Conflict", "Not Found"
            Detail = detail,                                    // the human-readable explanation
            Instance = context.Request.Path
        };
        problem.Extensions["traceId"] = context.TraceIdentifier;

        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        await context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json");
    }
}
