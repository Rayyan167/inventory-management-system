namespace Inventory.Api.Exceptions;

/// <summary>
/// An "expected" error with a message that is safe to show to the user,
/// e.g. "Insufficient stock" or "A product with SKU 'KB-100' already exists".
/// Services throw it; ExceptionHandlingMiddleware turns it into a ProblemDetails response
/// with the given status code. Any other exception type becomes a 500.
/// </summary>
public class AppException : Exception
{
    public int StatusCode { get; }

    public AppException(string message, int statusCode = StatusCodes.Status400BadRequest)
        : base(message)
    {
        StatusCode = statusCode;
    }

    // Small factory methods so services read naturally: throw AppException.NotFound("...").
    public static AppException NotFound(string message) => new(message, StatusCodes.Status404NotFound);

    public static AppException Conflict(string message) => new(message, StatusCodes.Status409Conflict);
}
