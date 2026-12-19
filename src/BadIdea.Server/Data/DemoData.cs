using BadIdea.Contracts;
using BadIdea.Server.Jobs;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Data;

/// <summary>
/// Demo work for the screens that the export leaves empty (#13): a job in Entry that is ready to release, and for each
/// station (Brake, Weld, Blast, Tap, Finishing) a job whose laser work is done and that waits at that station, scheduled
/// for today. The load adds it after the laser demo jobs when <c>Seed:DemoStations</c> is true (the default).
/// </summary>
public static class DemoData
{
    /// <summary>The station of each demo job, with the real job that it repeats.</summary>
    private static readonly (string Process, int Source)[] StationJobs =
        [("Brake", 1006), ("Weld", 1014), ("Blast", 1009), ("Tap", 1015), ("Finishing", 1008)];

    public static async Task AddAsync(ShopDb db)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var now = DateTime.UtcNow;
        var nextJobId = await db.Jobs.MaxAsync(j => j.JobId) + 1;
        var steps = await Steps.ReadAsync(db);

        // Entry: a complete job that a person can release with "Move To Job Queue".
        var entry = await CopyAsync(db, 1010, nextJobId++, today, "Demo: ready to release");
        db.Add(entry);
        await db.SaveChangesAsync();

        foreach (var (process, source) in StationJobs)
        {
            var job = await CopyAsync(db, source, nextJobId++, today, $"Demo: waiting at {process}");
            db.Add(job);
            await JobRelease.ReleaseAsync(db, job);
            await AdvanceAsync(db, steps, job, steps.Sequence(process), now.AddHours(-2), Schedule(today));
        }
    }

    /// <summary>
    /// The schedule date of a task that the demo makes Ready. Today the station queues show task.schedule_date, and
    /// nothing else schedules a task. #11 (scheduling): when it adds its own schedule, set it here, so that the demo
    /// work is "scheduled for today" in that screen too.
    /// </summary>
    public static DateOnly? Schedule(DateOnly day) => day;

    /// <summary>A new job in Entry with the product, cut sheet, laser, customer and quantity of a real job.</summary>
    internal static async Task<Job> CopyAsync(ShopDb db, int sourceId, int jobId, DateOnly start, string description)
    {
        var source = await db.Jobs.AsNoTracking().SingleAsync(j => j.JobId == sourceId);
        return new Job
        {
            JobId = jobId,
            ProductId = source.ProductId,
            QuantityOrdered = source.QuantityOrdered,
            Customer = source.Customer,
            Description = description,
            JobStatusId = JobStates.Entry,
            StartDate = start,
            DueDate = start.AddDays(source.DueDate is { } due && source.StartDate is { } from ? due.DayNumber - from.DayNumber : 14),
            Priority = source.Priority,
            ShippingId = source.ShippingId,
            CutSheetId = source.CutSheetId,
            LaserId = source.LaserId,
            LaserScheduleDate = start,
        };
    }

    /// <summary>The sequences of the processes and the task statuses, read one time.</summary>
    internal sealed record Steps(Dictionary<string, int> Processes, Dictionary<string, int> Statuses)
    {
        public static async Task<Steps> ReadAsync(ShopDb db) => new(
            await db.Processes.ToDictionaryAsync(p => p.ProcessId, p => p.Sequence),
            await db.ProcessStatuses.ToDictionaryAsync(s => s.StatusId, s => s.Sequence));

        public int Sequence(string process) => Processes[process];
    }

    /// <summary>
    /// Takes a released job to a later step, as the laser and station commands would: the laser run is recorded and
    /// done, each task before <paramref name="sequence"/> is Completed, and the next task of each line is Ready
    /// (BR-LASER-06). A line with no task left is complete; a job with no task left is Completed (BR-JOB-09), else it is
    /// In Progress (BR-JOB-08). A sequence after the last process completes the job.
    /// </summary>
    internal static async Task AdvanceAsync(ShopDb db, Steps steps, Job job, int sequence, DateTime laserStart, DateOnly? schedule)
    {
        var tasks = await db.SubJobTasks.Where(t => t.JobId == job.JobId).ToListAsync();
        foreach (var task in tasks.Where(t => t.ProcessSequence < sequence || t.TaskStatusId != TaskStates.Waiting))
            Set(task, task.ProcessSequence < sequence ? TaskStates.Completed : TaskStates.Waiting);
        await db.SaveChangesAsync(); // first close the open tasks: the index permits one open task for each line

        foreach (var line in await db.SubJobs.Where(s => s.JobId == job.JobId).ToListAsync())
        {
            var next = tasks.Where(t => t.ProductId == line.ProductId && t.TaskStatusId != TaskStates.Completed).MinBy(t => t.ProcessSequence);
            if (next is null) line.CompletedAt = laserStart.AddHours(1);
            else
            {
                Set(next, TaskStates.Ready);
                next.ScheduleDate = schedule;
            }
        }
        job.JobStatusId = tasks.All(t => t.TaskStatusId == TaskStates.Completed) ? JobStates.Completed : JobStates.InProgress;
        db.Add(new LaserRunRow
        {
            JobId = job.JobId,
            TimeStart = laserStart,
            TimeStop = laserStart.AddMinutes(45),
            LaserId = job.LaserId,
            CutSheetId = job.CutSheetId,
            CutSheetFileId = await db.CutSheetFiles
                .Where(f => f.CutSheetId == job.CutSheetId && f.LaserId == job.LaserId)
                .Select(f => f.CutSheetFileId).SingleOrDefaultAsync(),
        });
        await db.SaveChangesAsync();

        void Set(SubJobTask task, string status)
        {
            task.TaskStatusId = status;
            task.StatusSequence = steps.Statuses[status];
        }
    }
}
