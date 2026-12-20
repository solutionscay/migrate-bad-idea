namespace BadIdea.Server;

/// <summary>
/// The shop's day (#11): the dates that the server sets for "today" (the start date of a new job, the demo and
/// generated work, the day that the schedule screens open on) are days in the shop's time zone, not in UTC. The zone
/// is the time zone of the server computer, or the setting <c>Shop:TimeZone</c> (an IANA id such as America/Chicago)
/// when the server runs in a different zone, for example in a container on UTC.
/// </summary>
public sealed class ShopClock
{
    private readonly TimeProvider _time;

    public ShopClock(IConfiguration config, TimeProvider time)
    {
        _time = time;
        var id = config["Shop:TimeZone"];
        try
        {
            Zone = string.IsNullOrWhiteSpace(id) ? TimeZoneInfo.Local : TimeZoneInfo.FindSystemTimeZoneById(id.Trim());
        }
        catch (TimeZoneNotFoundException)
        {
            throw new InvalidOperationException($"Shop:TimeZone \"{id}\" is not a time zone. Use an IANA id, for example America/Chicago.");
        }
    }

    public TimeZoneInfo Zone { get; }

    /// <summary>The date in the shop at this moment.</summary>
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_time.GetUtcNow(), Zone).DateTime);
}
