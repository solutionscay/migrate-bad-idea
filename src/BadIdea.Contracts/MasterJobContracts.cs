namespace BadIdea.Contracts;

// The contracts of the Master Job Queue (UI-01) and of the job status commands of all screens (OP-JOB-04, OP-JOB-05).

/// <summary>The screens that have a job status list (BR-JOB-10). The server keeps the list of each one.</summary>
public static class StatusScreens
{
    /// <summary>Job Entry: Canceled, In Queue, Entry, On Hold, Pending.</summary>
    public const string Entry = "entry";

    /// <summary>Master Job Queue: the same list as Job Entry.</summary>
    public const string Master = "master";

    /// <summary>The queue and scheduling screens: Canceled, In Queue, In Progress, On Hold, Pending.</summary>
    public const string Queue = "queue";

    public static readonly string[] All = [Entry, Master, Queue];
}

/// <summary>The refusal codes of the status commands, besides the shared <see cref="ErrorCodes"/>.</summary>
public static class JobStatusErrorCodes
{
    /// <summary>BR-JOB-10: the status is not in the status list of the screen, or it is "Completed".</summary>
    public const string TransitionNotAllowed = "transition_not_allowed";
}

/// <summary>A line of the job (Items on Order), with the image of its part for Item Detail.</summary>
public record MasterLine(int? PartQuantity, string ProductId, string? ProductDescription, int? PartsShipped, long? ProductImageFileId);

/// <summary>A task of a line (Task Detail). The "Completed" pseudo-task is not one (BR-STATION-08).</summary>
public record JobTask(string ProductId, string? ProductDescription, string ProcessId, string TaskStatusId);

/// <summary>One job as the Master Job Queue shows it: Job Detail, Items on Order and Task Detail.</summary>
/// <param name="CancelReason">Why the job was canceled, for a canceled job.</param>
public record MasterJobDetail(
    int JobId,
    int Version,
    string? JobStatusId,
    string? Customer,
    string? Description,
    string? ShippingId,
    int? Priority,
    DateOnly? DueDate,
    DateOnly? StartDate,
    string? ProductId,
    int? QuantityOrdered,
    string? CutSheetId,
    string? LaserId,
    string? CancelReason,
    IReadOnlyList<MasterLine> Lines,
    IReadOnlyList<JobTask> Tasks,
    IReadOnlyList<string> AllowedActions);

/// <summary>OP-JOB-04: a status from the status list of a screen. "Canceled" also needs the reason.</summary>
public record StatusCommand(string? Status, string? Screen, int? Version, string? Reason = null);

/// <summary>OP-JOB-05: the reason is required; the job keeps it.</summary>
public record CancelCommand(string? Reason, int? Version);
