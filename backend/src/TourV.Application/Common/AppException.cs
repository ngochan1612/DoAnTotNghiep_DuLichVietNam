namespace TourV.Application.Common;

/// <summary>
/// Business error with an HTTP status and a Vietnamese message for the user.
/// The API turns it into a ProblemDetails response.
/// </summary>
public class AppException : Exception
{
    public AppException(int statusCode, string code, string message, IDictionary<string, string[]>? errors = null)
        : base(message)
    {
        StatusCode = statusCode;
        Code = code;
        Errors = errors;
    }

    public int StatusCode { get; }
    /// <summary>Stable English error code the client can switch on, e.g. "email_not_confirmed".</summary>
    public string Code { get; }
    public IDictionary<string, string[]>? Errors { get; }

    public static AppException Validation(IDictionary<string, string[]> errors)
        => new(400, "validation_failed", Messages.ValidationFailed, errors);
    public static AppException BadRequest(string code, string message) => new(400, code, message);
    public static AppException Unauthorized(string code, string message) => new(401, code, message);
    public static AppException Forbidden(string code, string message) => new(403, code, message);
    public static AppException NotFound(string message) => new(404, "not_found", message);
    public static AppException Conflict(string code, string message) => new(409, code, message);
    public static AppException TooManyRequests(string code, string message) => new(429, code, message);
    public static AppException ServiceUnavailable(string code, string message) => new(503, code, message);
}
