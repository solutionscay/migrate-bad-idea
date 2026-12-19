using System.Text.Json;

namespace BadIdea.Contracts;

/// <summary>JSON settings used on both sides: snake_case names, as in migration/plan/05_api_design.md.</summary>
public static class ApiJson
{
    public static void Configure(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
        options.PropertyNameCaseInsensitive = true;
    }

    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Configure(options);
        return options;
    }
}

public static class ApiRoutes
{
    public const string Base = "/api/v1";
    public const string Hub = "/hubs/events";
    public const string QueueChanged = "queue.changed";
}

/// <summary>Task and laser states (data of the FileMaker table ProcessStatus).</summary>
public static class TaskStates
{
    public const string Waiting = "Waiting";
    public const string Ready = "Ready";
    public const string InWork = "In Work";
    public const string Paused = "Paused";
    public const string Completed = "Completed";
}

/// <summary>Job states that the laser rules use (data of the FileMaker table OrderStatus).</summary>
public static class JobStates
{
    public const string Entry = "Entry";
    public const string InQueue = "In Queue";
    public const string InProgress = "In Progress";
    public const string Completed = "Completed";
    public const string Canceled = "Canceled";
    public const string OnHold = "On Hold";
    public const string Pending = "Pending";
}

/// <summary>The four laser commands. The value is also the last part of the URL.</summary>
public static class LaserActions
{
    public const string Start = "start";
    public const string Resume = "resume";
    public const string Pause = "pause";
    public const string Complete = "complete";
}

/// <summary>The codes of refusals (plan 05, "Errors, concurrency, and observability"). A client acts on the code.</summary>
public static class ErrorCodes
{
    public const string BadRequest = "bad_request";
    public const string NotFound = "not_found";
    public const string StaleVersion = "stale_version";
    public const string LaserBusy = "laser_busy";
    public const string LaserNotAssigned = "laser_not_assigned";
    public const string InvalidJobState = "invalid_job_state";
    public const string InvalidTaskState = "invalid_task_state";
    public const string NoOpenRun = "no_open_run";
    public const string OpenEntryExists = "open_entry_exists";
    public const string DuplicateKey = "duplicate_key";
    public const string InUse = "in_use";
    public const string ValidationFailed = "validation_failed";
    public const string ServerError = "server_error";
}

/// <summary>
/// The lists that a change event names. A screen reads its list again when an event names it.
/// A station queue has the name of its process in lower case.
/// </summary>
public static class ChangeScopes
{
    public const string Laser = "laser";
    public const string Jobs = "jobs";
    public const string Schedule = "schedule";

    /// <summary>The queue of a process: "laser", "brake", "weld" and so on.</summary>
    public static string Queue(string processId) => processId.ToLowerInvariant();
}

public record LaserQueueRow(
    int JobId,
    string? ProductId,
    string? Description,
    int? Priority,
    string? Task,
    string? LaserStatus,
    string? JobStatusId,
    string? LaserId,
    DateOnly? LaserScheduleDate,
    DateOnly? DueDate);

public record JobLine(int? PartQuantity, string ProductId, string? ProductDescription, int? PartsShipped);

public record LaserRun(
    long Id,
    string? LaserId,
    DateTime TimeStart,
    DateTime? TimeStop,
    double? ElapsedSeconds,
    string? RecordedBy,
    int Version) : ITimeEntry;

/// <summary>A command that the job state permits, but that the server refuses now.</summary>
public record BlockedAction(string Action, string Code, string Detail);

public partial record JobDetail(
    int JobId,
    int Version,
    string? ProductId,
    int? QuantityOrdered,
    string? Customer,
    string? Description,
    string? JobStatusId,
    DateOnly? DueDate,
    DateOnly? StartDate,
    int? Priority,
    string? ShippingId,
    string? LaserStatus,
    string? LaserId,
    DateOnly? LaserScheduleDate,
    string? CutSheetId,
    string? CutSheetDescription,
    string? CutSheetNotes,
    string? CutSheetFileId,
    string? MaterialId,
    long? CutSheetImageFileId,
    int? SheetsNeeded,
    double? LaserTimePerSheetSeconds,
    double? EstimatedSeconds,
    double ActualLaserSeconds,
    IReadOnlyList<JobLine> Lines,
    IReadOnlyList<LaserRun> LaserRuns,
    IReadOnlyList<string> AllowedActions,
    BlockedAction? Blocked);

/// <param name="Version">The job version (row_version) that the operator saw.</param>
/// <param name="OperatorId">The operator from the picker. There is no sign-in in this demo.</param>
public record LaserCommand(int? Version, long? OperatorId);

public record Operator(long Id, string DisplayName);

/// <summary>
/// Error body (RFC 9457 problem details), with the fields that the plan adds. Detail is a text for the user: it never
/// contains text of the database or of the program. Current is the record as it is now, for a refused command.
/// </summary>
public record ApiProblem<TCurrent>(
    string Type,
    string Title,
    int Status,
    string Code,
    string Detail,
    IReadOnlyList<FieldError>? Errors = null,
    TCurrent? Current = default);

/// <summary>A value that is not valid (422).</summary>
public record FieldError(string Field, string Code);

/// <summary>SignalR event, sent after each saved command, once for each list it changed. It carries ids only; the client reads the data again through the API.</summary>
public record QueueChanged(string Scope, int? JobId = null, long? TaskId = null);
