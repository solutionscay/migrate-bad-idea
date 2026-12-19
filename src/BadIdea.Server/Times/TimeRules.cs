using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;

namespace BadIdea.Server.Times;

/// <summary>
/// The rules of the time editor (OP-TIME-01, BR-TIME-11): a person corrects the start, the stop and (at a station)
/// the quantity of a record. A person cannot add or delete a record. The same rules make allowed_actions.
/// </summary>
public static class TimeRules
{
    /// <summary>UI-07: the laser runs of a job can be edited after the laser step is complete, as in FileMaker (key 154).</summary>
    public static IEnumerable<string> LaserActions(string? laserStatus) =>
        laserStatus == TaskStates.Completed ? [TimeActions.EditTimes] : [];

    /// <summary>UI-08: the time entries of a station task can always be edited, as in FileMaker (no hide rule).</summary>
    public static IEnumerable<string> TaskActions(SubJobTask task) =>
        Stations.All.Contains(task.ProcessId) ? [TimeActions.EditTimes] : [];

    /// <summary>
    /// The checks of the values. isOpen: the record has no stop time; Pause or Complete sets it, not the editor.
    /// A closed record keeps a stop time. No time is after the time of the server (BR-TIME-09).
    /// </summary>
    public static RefusedException? CheckValues(TimeEntryEdit edit, bool isOpen, bool hasQuantity, DateTime now)
    {
        if (edit.TimeStart is not { } start)
            return Invalid("time_start", TimeErrorCodes.StartRequired, "Type the start time.");
        if (isOpen && edit.TimeStop is not null)
            return Refusals.Conflict(TimeErrorCodes.EntryIsOpen, "This time record is still running. Pause or Complete sets its stop time.");
        if (!isOpen && edit.TimeStop is null)
            return Invalid("time_stop", TimeErrorCodes.StopRequired, "Type the stop time. A finished time record keeps its stop time.");
        if (start > now)
            return Invalid("time_start", TimeErrorCodes.TimeInFuture, "The start time is later than now.");
        if (edit.TimeStop is { } stop && stop > now)
            return Invalid("time_stop", TimeErrorCodes.TimeInFuture, "The stop time is later than now.");
        if (edit.TimeStop is { } end && end < start)
            return Invalid("time_stop", TimeErrorCodes.StopBeforeStart, "The stop time is before the start time.");
        if (!hasQuantity && edit.Quantity is not null)
            return Invalid("quantity", TimeErrorCodes.QuantityNotAllowed, "A laser run has no quantity.");
        if (edit.Quantity < 0)
            return Invalid("quantity", TimeErrorCodes.QuantityNegative, "The quantity cannot be less than 0.");
        return null;
    }

    private static RefusedException Invalid(string field, string code, string detail) =>
        new(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, detail, [new FieldError(field, code)]);

    /// <summary>The server keeps UTC. A time without a zone is UTC; a local time is changed to UTC.</summary>
    public static DateTime? Utc(DateTime? value) => value switch
    {
        null => null,
        { Kind: DateTimeKind.Local } local => local.ToUniversalTime(),
        { Kind: DateTimeKind.Unspecified } other => DateTime.SpecifyKind(other, DateTimeKind.Utc),
        { } utc => utc,
    };
}
