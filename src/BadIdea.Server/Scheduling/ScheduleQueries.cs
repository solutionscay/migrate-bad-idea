using BadIdea.Contracts;
using BadIdea.Server.Data;
using BadIdea.Server.Laser;
using BadIdea.Server.Times;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Scheduling;

/// <summary>OP-SCHED-03: the work of one day and its total, for a laser or for a station process.</summary>
public class ScheduleQueries(ShopDb db, LaserQueries laser, TimeQueries times)
{
    /// <summary>
    /// BR-SCHED-01: the jobs with this laser and this laser date, and the sum of their estimated laser times. The list
    /// and the total use the same date and laser (OD-06-08). Completed jobs stay, as in FileMaker; canceled jobs leave.
    /// </summary>
    public async Task<ScheduleDay> LaserDayAsync(DateOnly date, string laserId)
    {
        var jobs = await db.Jobs.AsNoTracking()
            .Where(j => j.LaserId == laserId && j.LaserScheduleDate == date && j.JobStatusId != JobStates.Canceled)
            .OrderBy(j => j.JobId).ToListAsync();
        var ids = jobs.Select(j => j.JobId).ToList();
        var tasks = (await db.SubJobTasks.AsNoTracking().Where(t => ids.Contains(t.JobId) && t.ProcessId == Process.Laser).ToListAsync())
            .ToLookup(t => t.JobId);
        var items = new List<DayItem>();
        foreach (var job in jobs)
        {
            var (_, sheets, average) = await laser.LaserEstimateAsync(job);
            items.Add(new DayItem(job.JobId, null, job.ProductId, job.Description, LaserRules.LaserStatus(tasks[job.JobId]),
                job.DueDate, job.Priority, sheets * average));
        }
        return Day(date, laserId, items);
    }

    /// <summary>
    /// BR-SCHED-02, BR-SCHED-03: the tasks of this process with this date, and the sum of their estimates. Only the tasks
    /// of this process count (OD-06-09; FileMaker added the tasks of all stations). Completed tasks stay.
    /// </summary>
    public async Task<ScheduleDay> StationDayAsync(string process, DateOnly date)
    {
        var rows = await (
            from task in db.SubJobTasks
            join job in db.Jobs on task.JobId equals job.JobId
            join line in db.SubJobs on new { task.JobId, task.ProductId } equals new { line.JobId, line.ProductId }
            join part in db.Products on task.ProductId equals part.ProductId
            where task.ProcessId == process && task.ScheduleDate == date && job.JobStatusId != JobStates.Canceled
            orderby job.JobId, task.ProductId
            select new { task.Id, job.JobId, task.ProductId, part.Description, task.TaskStatusId, job.DueDate, job.Priority, line.PartQuantity })
            .ToListAsync();
        var averages = new Dictionary<string, double?>();
        var items = new List<DayItem>();
        foreach (var row in rows)
        {
            if (!averages.TryGetValue(row.ProductId, out var average))
                averages[row.ProductId] = average = await times.AverageAsync(row.ProductId, process);
            items.Add(new DayItem(row.JobId, row.Id, row.ProductId, row.Description, row.TaskStatusId, row.DueDate, row.Priority,
                TimeQueries.Estimate(average, process, row.PartQuantity)));
        }
        return Day(date, process, items);
    }

    /// <summary>A missing estimate adds nothing to the total.</summary>
    private static ScheduleDay Day(DateOnly date, string resource, List<DayItem> items)
    {
        var total = items.Sum(i => i.EstimatedSeconds ?? 0);
        return new ScheduleDay(date, resource, items, total, ScheduleRules.IsFull(total));
    }
}
