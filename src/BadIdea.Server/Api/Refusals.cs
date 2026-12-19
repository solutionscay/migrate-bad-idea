using BadIdea.Contracts;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Api;

/// <summary>
/// The server refused a request. Code and Detail go to the client as application/problem+json (see
/// <see cref="ProblemMiddleware"/>). Detail is a text for the user: never text of the database or of the program.
/// </summary>
public class RefusedException(int status, string code, string detail, IReadOnlyList<FieldError>? errors = null) : Exception(detail)
{
    public int Status => status;
    public string Code => code;
    public string Detail => Message;
    public IReadOnlyList<FieldError>? Errors => errors;

    /// <summary>The record as it is now, for a refused command (plan 05: the body of a 409 has "current").</summary>
    public object? Current { get; set; }
}

/// <summary>The refusals that all commands use, and the translation of database errors into refusals.</summary>
public static class Refusals
{
    private const int SqliteConstraint = 19;
    private const int SqliteConstraintCheck = 275, SqliteConstraintForeignKey = 787, SqliteConstraintNotNull = 1299,
        SqliteConstraintPrimaryKey = 1555, SqliteConstraintUnique = 2067;

    public static RefusedException BadRequest(string detail) => new(StatusCodes.Status400BadRequest, ErrorCodes.BadRequest, detail);

    public static RefusedException NotFound(string detail) => new(StatusCodes.Status404NotFound, ErrorCodes.NotFound, detail);

    /// <param name="subject">What changed, for the user, for example "job 1018".</param>
    public static RefusedException Stale(string subject) => new(StatusCodes.Status409Conflict, ErrorCodes.StaleVersion,
        $"A different client changed {subject}. The screen now shows the new data; look at it and try again.");

    /// <summary>A state guard of the business rules (409).</summary>
    public static RefusedException Conflict(string code, string detail) => new(StatusCodes.Status409Conflict, code, detail);

    /// <summary>
    /// The version check of plan 05: a command or an edit sends the version of the record that the user saw.
    /// A different version means that a different client changed the record in the meantime.
    /// </summary>
    public static void CheckVersion(int? sent, int current, string subject)
    {
        if (sent is null) throw BadRequest($"The request has no version of {subject}.");
        if (sent != current) throw Stale(subject);
    }

    /// <summary>
    /// The partial unique indexes back up the guards (plan 04). When one of them refuses a row, the user gets the
    /// refusal of the guard, not "duplicate key". The key is the column list in the SQLite error.
    /// </summary>
    private static readonly Dictionary<string, (string Code, string Detail)> IndexGuards = new()
    {
        ["laser_task_times.laser_id"] = (ErrorCodes.LaserBusy, "The laser already runs a different job. Pause or complete that job first."),
        ["laser_task_times.job_id"] = (ErrorCodes.InvalidTaskState, "The job already runs on a laser."),
        ["sub_job_task.job_id, sub_job_task.product_id"] = (ErrorCodes.InvalidTaskState, "This line of the job already has an open task."),
        ["task_times.job_id, task_times.product_id, task_times.process_id"] = (ErrorCodes.OpenEntryExists, "This task already has an open time entry."),
    };

    /// <summary>The checks of the database, as texts for the user and the field they are about.</summary>
    private static readonly Dictionary<string, (string Field, string Detail)> Checks = new()
    {
        ["job_priority_ck"] = ("priority", "The priority must be 1, 2 or 3."),
    };

    /// <summary>
    /// Translates an error of the database (plan 05: unique → 409 duplicate_key or the code of the guard, reference →
    /// 409 in_use, check and not null → 422 validation_failed). Null if the exception is not one of those.
    /// </summary>
    public static RefusedException? FromDatabase(Exception exception, string subject)
    {
        if (exception is DbUpdateConcurrencyException) return Stale(subject);
        if (exception is not DbUpdateException { InnerException: SqliteException { SqliteErrorCode: SqliteConstraint } sqlite })
            return null;
        var detail = sqlite.Message;
        switch (sqlite.SqliteExtendedErrorCode)
        {
            case SqliteConstraintUnique or SqliteConstraintPrimaryKey:
                var columns = After(detail, "constraint failed: ");
                return IndexGuards.TryGetValue(columns, out var guard)
                    ? Conflict(guard.Code, guard.Detail)
                    : Conflict(ErrorCodes.DuplicateKey, "A record with this name or number already exists.");
            case SqliteConstraintForeignKey:
                return Conflict(ErrorCodes.InUse,
                    "The change refers to a record that does not exist, or it removes a record that other records use.");
            case SqliteConstraintCheck:
                var check = Checks.TryGetValue(After(detail, "constraint failed: "), out var known) ? known : (Field: "", Detail: "A value is outside the allowed range.");
                return new RefusedException(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, check.Detail,
                    check.Field == "" ? null : [new FieldError(check.Field, "out_of_range")]);
            case SqliteConstraintNotNull:
                return new RefusedException(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, "A required value is missing.");
            default:
                return null;
        }
    }

    private static string After(string text, string marker)
    {
        var start = text.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        return start < 0 ? "" : text[(start + marker.Length)..].TrimEnd('.', '\'', ' ');
    }
}
