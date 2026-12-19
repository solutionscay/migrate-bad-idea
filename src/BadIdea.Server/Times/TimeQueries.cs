using BadIdea.Contracts;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Times;

/// <summary>The averages and the estimates of the station tasks (OP-TIME-02: BR-TIME-06, BR-TIME-08).</summary>
public class TimeQueries(ShopDb db)
{
    /// <summary>
    /// BR-TIME-06: the average time of a part for a process = the sum of the times / the sum of the quantities, in full
    /// seconds. Only closed records count (D-06): an open record has no time yet. Only the start of a task records a
    /// quantity (BR-STATION-05), so the quantity of a task counts once and the time of all its records counts.
    /// Null when there is no quantity (no records, or a sum of 0).
    /// </summary>
    public async Task<double?> AverageAsync(string productId, string processId)
    {
        var closed = await db.TaskTimes.AsNoTracking()
            .Where(t => t.ProductId == productId && t.ProcessId == processId && t.TimeStop != null)
            .Select(t => new { t.TimeStart, t.TimeStop, t.Quantity }).ToListAsync();
        var quantity = closed.Sum(t => t.Quantity ?? 0);
        if (quantity <= 0) return null;
        var seconds = closed.Sum(t => (t.TimeStop!.Value - t.TimeStart).TotalSeconds);
        return Math.Round(seconds / quantity, MidpointRounding.AwayFromZero); // FileMaker Round(x; 0)
    }

    /// <summary>The average of each station process for one part (A#50, GET /products/{id}/averages).</summary>
    public async Task<List<ProcessAverage>> AveragesAsync(string productId)
    {
        var result = new List<ProcessAverage>();
        foreach (var station in Stations.All) result.Add(new ProcessAverage(station, await AverageAsync(productId, station)));
        return result;
    }

    /// <summary>
    /// BR-TIME-08: the estimate of a task = the average x the quantity of the line. Empty without an average, and for
    /// the laser and the "Completed" step: the laser has its own estimate per sheet (BR-TIME-04).
    /// </summary>
    public static double? Estimate(double? average, string processId, int? lineQuantity) =>
        Stations.All.Contains(processId) && average is { } perPart && lineQuantity is { } quantity ? perPart * quantity : null;
}
