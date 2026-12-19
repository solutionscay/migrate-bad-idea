namespace BadIdea.Contracts;

// The contracts of the station queues (UI-08; OP-STATION-01 to OP-STATION-04): Brake, Weld, Blast, Tap and Finishing.

/// <summary>The five stations after the laser, in the order of their process sequence. The value is the process id.</summary>
public static class Stations
{
    public const string Brake = "Brake";
    public const string Weld = "Weld";
    public const string Blast = "Blast";
    public const string Tap = "Tap";
    public const string Finishing = "Finishing";

    public static readonly string[] All = [Brake, Weld, Blast, Tap, Finishing];

    /// <summary>The station of a route or page key part ("brake"), or null for an unknown name.</summary>
    public static string? FromKey(string key) => All.FirstOrDefault(s => s.Equals(key, StringComparison.OrdinalIgnoreCase));

    /// <summary>The name in a route or page key: "brake".</summary>
    public static string Key(string station) => station.ToLowerInvariant();
}

/// <summary>The four station commands. The value is also the last part of the URL.</summary>
public static class TaskActions
{
    public const string Start = "start";
    public const string Resume = "resume";
    public const string Pause = "pause";
    public const string Complete = "complete";

    public static readonly string[] All = [Start, Resume, Pause, Complete];
}

/// <summary>The refusal codes of the station commands, besides the shared <see cref="ErrorCodes"/>.</summary>
public static class TaskErrorCodes
{
    /// <summary>Pause or complete, but the task has no open time entry.</summary>
    public const string NoOpenEntry = "no_open_entry";
}

/// <summary>A time record: a laser run, or a time entry of a station task. The Time Worked list shows both.</summary>
/// <summary>A time record: a laser run or a time entry of a station task. Id and Version are for the editor (OP-TIME-01).</summary>
public interface ITimeEntry
{
    long Id { get; }
    int Version { get; }
    int? Quantity => null; // a laser run has no quantity
    DateTime TimeStart { get; }
    DateTime? TimeStop { get; }
    double? ElapsedSeconds { get; }
    string? RecordedBy { get; }
}

/// <summary>A line in a station queue: the open task of the line at this station, or with "Task Complete" a completed task.</summary>
/// <param name="Description">The description of the part of the line, as in FileMaker.</param>
public record StationQueueRow(
    long TaskId,
    int JobId,
    string ProductId,
    string? Description,
    int? Priority,
    string Task,
    string TaskStatus,
    string? JobStatusId,
    DateOnly? ScheduleDate,
    DateOnly? DueDate);

/// <summary>A time entry of a station task (task_times). The quantity is that of the line on a start, and empty on a resume.</summary>
public record TaskTimeEntry(long Id, DateTime TimeStart, DateTime? TimeStop, double? ElapsedSeconds, int? Quantity, string? RecordedBy,
    int Version) : ITimeEntry;

/// <summary>A line of the job (Items on Order of a station): Status is the process where the line is, or "Completed".</summary>
public record StationLine(int? PartQuantity, string ProductId, string? ProductDescription, string Status);

public record StationImage(long FileId, string? Caption);

/// <summary>A specification of a weld profile, as the station shows it (read only).</summary>
public record StationWeldSpec(string? WelderId, decimal? Amperage, string? Wire, string? Gas);

/// <summary>A weld profile or a tap tooling of the part, with its images and (weld) its specifications.</summary>
public record StationItem(int? Sequence, string Id, string? Description, string? Notes, IReadOnlyList<StationImage> Images,
    IReadOnlyList<StationWeldSpec> Specs);

/// <summary>
/// The station data of the part (UI-08, one panel for each process). Brake: the brake profile and its step images.
/// Weld: the weld profiles (Items). Blast: the blast profile. Tap: the tap tooling (Items). Finishing: the notes and images.
/// </summary>
public record StationPanel(string? ProfileId, string? ProfileDescription, string? Notes, IReadOnlyList<StationItem> Items,
    IReadOnlyList<StationImage> Images);

/// <summary>One task of a station, as its queue screen shows it.</summary>
/// <param name="Version">The version of the task (sub_job_task.row_version). A command sends it, not the job version.</param>
/// <param name="LineAt">The process of the open task of the line, or null when the line is complete.</param>
/// <param name="ActualSeconds">BR-TIME-07: the sum of the closed time entries.</param>
/// <param name="AverageSeconds">BR-TIME-06: the average time per part of the product for this process (#10).</param>
/// <param name="EstimatedSeconds">BR-TIME-08: the average x the quantity of the line; null without an average (#10).</param>
public partial record StationTask(
    long TaskId,
    int Version,
    int JobId,
    string ProductId,
    string? ProductDescription,
    string ProcessId,
    string TaskStatus,
    int? PartQuantity,
    DateOnly? ScheduleDate,
    double ActualSeconds,
    string? LineAt,
    IReadOnlyList<TaskTimeEntry> Times,
    IReadOnlyList<StationLine> Lines,
    StationPanel Panel,
    IReadOnlyList<string> AllowedActions,
    double? AverageSeconds,
    double? EstimatedSeconds);

/// <param name="Version">The task version (row_version) that the operator saw.</param>
/// <param name="OperatorId">The operator from the picker. There is no sign-in in this demo.</param>
public record TaskCommand(int? Version, long? OperatorId);
