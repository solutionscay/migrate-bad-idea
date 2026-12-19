namespace BadIdea.Contracts;

// The contracts of the time editor, the averages and the estimates (OP-TIME-01, OP-TIME-02; #10).

public static class TimeActions
{
    /// <summary>
    /// In allowed_actions of a job (laser runs) and of a station task (time entries): the person can correct the time
    /// records ("Edit Time Worked"). The laser: after the laser step is complete. A station: always.
    /// </summary>
    public const string EditTimes = "edit_times";
}

public static class TimeErrorCodes
{
    /// <summary>422: the stop time is before the start time.</summary>
    public const string StopBeforeStart = "stop_before_start";

    /// <summary>422: a closed record must keep a stop time.</summary>
    public const string StopRequired = "stop_required";

    /// <summary>422: the start time is missing.</summary>
    public const string StartRequired = "start_required";

    /// <summary>422: a time after the time of the server.</summary>
    public const string TimeInFuture = "time_in_future";

    /// <summary>422: a quantity below 0.</summary>
    public const string QuantityNegative = "quantity_negative";

    /// <summary>422: a quantity on a laser run (laser runs have none).</summary>
    public const string QuantityNotAllowed = "quantity_not_allowed";

    /// <summary>409: the record is open. Pause or Complete sets its stop time, not the editor.</summary>
    public const string EntryIsOpen = "entry_is_open";
}

/// <summary>
/// OP-TIME-01: the corrected values of one time record (BR-TIME-11). All values go each time: the start, the stop
/// (null for an open record), and the quantity (station entries only; null for a laser run). Times are UTC.
/// </summary>
/// <param name="Version">The version (row_version) of the record that the person saw.</param>
public record TimeEntryEdit(int? Version, DateTime? TimeStart, DateTime? TimeStop, int? Quantity);

/// <summary>BR-TIME-06: the average time of one part for one process, in seconds per part. Null when there is none.</summary>
public record ProcessAverage(string ProcessId, double? AverageSeconds);
