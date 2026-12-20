namespace BadIdea.Contracts;

// The contracts of scheduling (OP-SCHED-01 to OP-SCHED-03, UI-09, UI-10; #11).

public static class ScheduleActions
{
    /// <summary>In allowed_actions of a job: the laser date can change (OP-SCHED-01).</summary>
    public const string SetLaserDate = "set_laser_date";

    /// <summary>In allowed_actions of a job: the laser can change (OP-SCHED-01). Not while the laser runs the job.</summary>
    public const string SetLaser = "set_laser";

    /// <summary>In allowed_actions of a station task: its date can change (OP-SCHED-02).</summary>
    public const string SetTaskDate = "set_schedule_date";
}

public static class ScheduleRules
{
    /// <summary>D-42: a day of 8:00 or more is full. Exactly 8:00 counts.</summary>
    public const double FullDaySeconds = 8 * 3600;

    public static bool IsFull(double totalSeconds) => totalSeconds >= FullDaySeconds;
}

/// <summary>OP-SCHED-01: the laser and the laser date of a job. Both go each time; null clears the value.</summary>
/// <param name="Version">The version of the job (row_version) that the person saw.</param>
public record LaserScheduleEdit(int? Version, string? LaserId, DateOnly? LaserScheduleDate);

/// <summary>OP-SCHED-02: the date of a station task; null clears it.</summary>
/// <param name="Version">The version of the task (row_version) that the person saw.</param>
public record TaskScheduleEdit(int? Version, DateOnly? ScheduleDate);

/// <summary>A row of a day list (UI-09 and UI-10): a job on the laser, or a task of a station.</summary>
/// <param name="TaskId">The station task; null for a laser job.</param>
/// <param name="Status">The laser status of the job, or the status of the task.</param>
/// <param name="EstimatedSeconds">BR-TIME-04 (laser) or BR-TIME-08 (station); null when there is no estimate.</param>
public record DayItem(
    int JobId,
    long? TaskId,
    string? ProductId,
    string? Description,
    string? Status,
    DateOnly? DueDate,
    int? Priority,
    double? EstimatedSeconds);

/// <summary>
/// OP-SCHED-03: the work of one day for one laser or one station process, and its total (BR-SCHED-01, BR-SCHED-02).
/// Completed work stays in the list and in the total, as in FileMaker. Full: the total is 8:00 or more (D-42).
/// </summary>
/// <param name="Resource">The laser ("Ventis 2") or the process ("Brake").</param>
public record ScheduleDay(DateOnly Date, string Resource, IReadOnlyList<DayItem> Items, double TotalSeconds, bool Full);

/// <summary>The shop's day (#11): the date in the shop's time zone, and the id of that zone.</summary>
public record ShopDay(DateOnly Date, string TimeZone);
