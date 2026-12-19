using BadIdea.Contracts;
using BadIdea.Server.Data;
using BadIdea.Server.Jobs;
using BadIdea.Server.Scheduling;
using BadIdea.Server.Times;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Laser;

/// <summary>Reads for the laser queue screen (OP-LASER-01, OP-TIME-02).</summary>
public class LaserQueries(ShopDb db)
{
    /// <summary>
    /// BR-LASER-01: jobs whose lowest open task is the laser step.
    /// With showCompleted, jobs whose laser step is complete.
    /// </summary>
    public async Task<List<LaserQueueRow>> QueueAsync(string? status, string? q, string? product, string? laserId, bool showCompleted)
    {
        var laserSequence = await db.Processes.Where(p => p.ProcessId == Process.Laser).Select(p => p.Sequence).SingleAsync();
        var jobIds = showCompleted
            ? db.SubJobTasks
                .Where(t => t.ProcessId == Process.Laser && t.TaskStatusId == TaskStates.Completed)
                .Select(t => t.JobId)
            : db.SubJobTasks
                .Where(t => LaserRules.OpenStates.Contains(t.TaskStatusId))
                .GroupBy(t => t.JobId)
                .Where(g => g.Min(t => t.ProcessSequence) == laserSequence)
                .Select(g => g.Key);

        var jobs = db.Jobs.AsNoTracking().Where(j => jobIds.Contains(j.JobId));
        jobs = jobs.Where(j => j.JobStatusId != JobStates.Canceled); // canceled jobs leave all queues (BR-JOB-11)
        if (!string.IsNullOrWhiteSpace(status)) jobs = jobs.Where(j => j.JobStatusId == status);
        if (!string.IsNullOrWhiteSpace(laserId)) jobs = jobs.Where(j => j.LaserId == laserId);
        if (!string.IsNullOrWhiteSpace(q)) jobs = jobs.Where(j => j.JobId.ToString().Contains(q.Trim()));
        if (!string.IsNullOrWhiteSpace(product))
        {
            var text = product.Trim().ToLower();
            jobs = jobs.Where(j => j.ProductId != null && j.ProductId.ToLower().Contains(text));
        }

        var found = await jobs.OrderBy(j => j.Priority).ThenBy(j => j.DueDate).ThenBy(j => j.JobId).ToListAsync();
        var foundIds = found.Select(j => j.JobId).ToList();
        var tasks = (await db.SubJobTasks.AsNoTracking().Where(t => foundIds.Contains(t.JobId)).ToListAsync())
            .ToLookup(t => t.JobId);

        return found.Select(job =>
        {
            var current = tasks[job.JobId].Where(t => LaserRules.OpenStates.Contains(t.TaskStatusId)).MinBy(t => t.ProcessSequence);
            return new LaserQueueRow(job.JobId, job.ProductId, job.Description, job.Priority, current?.ProcessId,
                LaserRules.LaserStatus(tasks[job.JobId]), job.JobStatusId, job.LaserId, job.LaserScheduleDate, job.DueDate);
        }).ToList();
    }

    public async Task<JobDetail?> JobAsync(int jobId)
    {
        var job = await db.Jobs.AsNoTracking().SingleOrDefaultAsync(j => j.JobId == jobId);
        if (job is null) return null;

        var laser = await db.Lasers.AsNoTracking().SingleOrDefaultAsync(l => l.LaserId == job.LaserId);
        var sheet = await db.CutSheets.AsNoTracking().SingleOrDefaultAsync(s => s.CutSheetId == job.CutSheetId);
        var tasks = await db.SubJobTasks.AsNoTracking().Where(t => t.JobId == jobId).ToListAsync();
        var lines = await (
            from line in db.SubJobs
            join product in db.Products on line.ProductId equals product.ProductId
            where line.JobId == jobId
            orderby line.ProductId
            select new JobLine(line.PartQuantity, line.ProductId, product.Description, line.PartsShipped)).ToListAsync();
        var runs = await RunsAsync(jobId);

        var (file, sheets, average) = await LaserEstimateAsync(job);

        var laserStatus = LaserRules.LaserStatus(tasks);
        string[] actions = [LaserActions.Start, LaserActions.Resume, LaserActions.Pause, LaserActions.Complete];
        var checks = actions.Select(action => (Action: action, Refusal: LaserRules.Check(action, job, laserStatus, laser))).ToList();
        var blocked = checks.FirstOrDefault(c => c.Refusal?.Code is ErrorCodes.LaserBusy or ErrorCodes.LaserNotAssigned);

        return new JobDetail(
            job.JobId, job.RowVersion, job.ProductId, job.QuantityOrdered, job.Customer, job.Description, job.JobStatusId,
            job.DueDate, job.StartDate, job.Priority, job.ShippingId, laserStatus, job.LaserId, job.LaserScheduleDate,
            job.CutSheetId, sheet?.Description, sheet?.Notes, file, sheet?.MaterialId, sheet?.ImageFileId,
            sheets, average, sheets * average, runs.Sum(r => r.ElapsedSeconds ?? 0), lines, runs,
            // The laser commands, then the header edits of UI-07 (OP-JOB-02, and the status list with cancel of #7).
            // A completed or canceled job keeps its header here.
            [.. checks.Where(c => c.Refusal is null).Select(c => c.Action), .. HeaderActions(job), .. TimeRules.LaserActions(laserStatus),
                .. ScheduleChecks.JobActions(job, laserStatus)],
            blocked.Refusal is { } refusal ? new BlockedAction(blocked.Action, refusal.Code, refusal.Detail) : null);
    }

    /// <summary>
    /// BR-JOB-03, BR-TIME-02, BR-TIME-03, BR-TIME-04: the program file of the sheet and laser, the sheets needed, and the
    /// average time of a sheet. The estimate is sheets x average. Only closed runs count (D-06). The laser queue and the
    /// laser schedule (BR-SCHED-01) use it.
    /// </summary>
    public async Task<(string? File, int? Sheets, double? Average)> LaserEstimateAsync(Job job)
    {
        var file = await db.CutSheetFiles.Where(f => f.CutSheetId == job.CutSheetId && f.LaserId == job.LaserId)
            .Select(f => f.CutSheetFileId).SingleOrDefaultAsync();
        var perSheet = await db.ProductsOnSheets.Where(p => p.CutSheetId == job.CutSheetId && p.ProductId == job.ProductId)
            .Select(p => p.Quantity).SingleOrDefaultAsync();
        int? sheets = job.QuantityOrdered is { } quantity && perSheet > 0 ? (int)Math.Ceiling(quantity / (double)perSheet) : null;
        var fileRuns = file is null ? [] : await db.LaserRuns.AsNoTracking()
            .Where(r => r.CutSheetId == job.CutSheetId && r.CutSheetFileId == file && r.TimeStop != null)
            .Select(r => new { r.TimeStart, r.TimeStop }).ToListAsync();
        double? average = fileRuns.Count == 0 ? null : fileRuns.Average(r => (r.TimeStop!.Value - r.TimeStart).TotalSeconds);
        return (file, sheets, average);
    }

    private static IEnumerable<string> HeaderActions(Job job) =>
        JobStatusRules.CheckCanChange(job) is null ? [JobActions.Update, .. JobStatusRules.Actions(job)] : [];

    public async Task<List<LaserRun>> RunsAsync(int jobId)
    {
        var rows = await (
            from run in db.LaserRuns
            join user in db.AppUsers on run.RecordedByUserId equals user.Id into users
            from user in users.DefaultIfEmpty()
            where run.JobId == jobId
            orderby run.TimeStart
            select new { run.Id, run.LaserId, run.TimeStart, run.TimeStop, run.RowVersion, Name = user == null ? null : user.DisplayName }).ToListAsync();
        return rows.Select(r => new LaserRun(r.Id, r.LaserId, r.TimeStart, r.TimeStop,
            (r.TimeStop - r.TimeStart)?.TotalSeconds, r.Name, r.RowVersion)).ToList();
    }
}
