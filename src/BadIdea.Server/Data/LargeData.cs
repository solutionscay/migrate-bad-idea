using BadIdea.Contracts;
using BadIdea.Server.Jobs;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Data;

/// <summary>
/// A large data set, to try the lists with many jobs (#13: "the lists are usable with 1,000 jobs"). The reset command
/// adds it with <c>--jobs N</c>. Each generated job repeats the product, cut sheet and laser of a real job, with its own
/// customer, quantity and dates, and is at one of the steps of the work: Entry, In Queue (at the laser), at a station,
/// or Completed. The same number gives the same data.
/// </summary>
public static class LargeData
{
    /// <summary>Adds jobs until the database has <paramref name="total"/> jobs.</summary>
    /// <returns>The number of jobs added.</returns>
    /// <param name="today">The shop's day (<see cref="ShopClock"/>).</param>
    public static async Task<int> AddJobsAsync(ShopDb db, int total, DateOnly today)
    {
        var count = await db.Jobs.CountAsync();
        if (count >= total) return 0;

        var sources = await db.Jobs.AsNoTracking()
            .Where(j => j.ProductId != null && j.CutSheetId != null && j.LaserId != null && j.QuantityOrdered > 0 && j.JobId < 1016)
            .OrderBy(j => j.JobId).Select(j => j.JobId).ToListAsync();
        var steps = await DemoData.Steps.ReadAsync(db);
        string[] stations = ["Brake", "Weld", "Blast", "Tap", "Finishing"];
        var random = new Random(13);
        var nextJobId = await db.Jobs.MaxAsync(j => j.JobId) + 1;

        await using var transaction = await db.Database.BeginTransactionAsync();
        for (var n = 1; n <= total - count; n++)
        {
            var start = today.AddDays(random.Next(-60, 8));
            var job = await DemoData.CopyAsync(db, sources[random.Next(sources.Count)], nextJobId++, start, $"Generated job {n}");
            job.Customer = $"Customer{random.Next(1, 41)}, Inc";
            job.QuantityOrdered = random.Next(1, 21);
            job.Priority = random.Next(1, 4);
            job.DueDate = start.AddDays(random.Next(3, 31));
            db.Add(job);
            var step = random.Next(100);
            if (step < 15)
                await db.SaveChangesAsync(); // Entry
            else
            {
                await JobRelease.ReleaseAsync(db, job); // In Queue, at the laser
                if (step >= 40)
                {
                    var completed = step >= 85;
                    var sequence = completed ? steps.Sequence(Process.CompletedMarker) : steps.Sequence(stations[random.Next(stations.Length)]);
                    var laserStart = (start > today ? today : start).ToDateTime(new TimeOnly(8, 0), DateTimeKind.Utc).AddMinutes(random.Next(0, 480));
                    await DemoData.AdvanceAsync(db, steps, job, sequence, laserStart,
                        completed ? null : DemoData.Schedule(today.AddDays(random.Next(-2, 5))));
                }
            }
            db.ChangeTracker.Clear(); // else each save looks at all the rows of the earlier jobs
        }
        await transaction.CommitAsync();
        return total - count;
    }
}
