using System.Globalization;
using Avalonia.Data.Converters;
using BadIdea.Contracts;

namespace BadIdea.Client;

/// <summary>Converts values to text for the screen.</summary>
public static class Format
{
    public static FuncValueConverter<DateOnly?, string> Date { get; } =
        new(DateText);

    /// <summary>The same text for code, for example for quick find.</summary>
    public static string DateText(DateOnly? value) => value?.ToString("d", CultureInfo.CurrentCulture) ?? "";

    public static FuncValueConverter<double?, string> Duration { get; } =
        new(value => value is { } seconds ? Text(TimeSpan.FromSeconds(seconds)) : "");

    public static FuncValueConverter<DateTime?, string> LocalTime { get; } =
        new(value => value?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? "running");

    /// <summary>The end of a run or time entry. The date shows only when it ended on a different day than it started.</summary>
    public static FuncValueConverter<ITimeEntry?, string> RunStop { get; } =
        new(run => run?.TimeStop?.ToLocalTime() is not { } stop ? run is null ? "" : "running"
            : stop.ToString(stop.Date == run.TimeStart.ToLocalTime().Date ? "t" : "g", CultureInfo.CurrentCulture));

    private static string Text(TimeSpan time) =>
        $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}";
}
