namespace KpiWorkbook.Api;

/// <summary>An error the user can act on; the API answers it with its status and message as JSON.</summary>
public sealed class AppError(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
    /// <summary>The week the error is about (an existing week that clashes), so the page can link to it.</summary>
    public Guid? WeekId { get; init; }
    public string Code => Status switch { 400 => "INVALID", 401 => "UNAUTHORIZED", 403 => "FORBIDDEN", 404 => "NOT_FOUND", 409 => "CONFLICT", 423 => "LOCKED", _ => "ERROR" };
    public static AppError Invalid(string message) => new(400, message);
    public static AppError NotFound(string what) => new(404, $"{what} was not found.");
    public static AppError Conflict(string message) => new(409, message);
    public static AppError Forbidden(string message) => new(403, message);
}
