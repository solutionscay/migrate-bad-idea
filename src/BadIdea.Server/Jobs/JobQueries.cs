using BadIdea.Contracts;
using BadIdea.Server.Data;
using BadIdea.Server.Laser;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Jobs;

/// <summary>
/// Reads for Job Entry and the Master Job Queue: the list (OP-JOB-07, view entry or master) and one job with its lists
/// and allowed_actions.
/// </summary>
public class JobQueries(ShopDb db, LaserQueries laser)
{
    /// <summary>BR-JOB-13: the default list of the Master Job Queue, In Queue, Pending and In Progress.</summary>
    public const int FirstMasterSequence = 1, LastMasterSequence = 3;

    /// <summary>
    /// BR-JOB-12 (view entry): with no status, the jobs whose status has the sequence 0 or 1 (Entry and In Queue).
    /// BR-JOB-13 (view master): the sequences 1 to 3. With a status, the jobs of that status. With anyStatus, all jobs
    /// (OD-06-13). The job number contains q; the product of the job or of one of its lines contains product. Sorted by
    /// job number.
    /// </summary>
    public Task<List<JobListRow>> ListAsync(string? status, bool anyStatus, string? q, string? product) =>
        ListAsync(status, anyStatus, q, product, JobRelease.FirstReleaseSequence, JobRelease.LastReleaseSequence);

    public Task<List<JobListRow>> MasterListAsync(string? status, bool anyStatus, string? q, string? product) =>
        ListAsync(status, anyStatus, q, product, FirstMasterSequence, LastMasterSequence);

    private async Task<List<JobListRow>> ListAsync(string? status, bool anyStatus, string? q, string? product, int first, int last)
    {
        var jobs = db.Jobs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status))
            jobs = jobs.Where(j => j.JobStatusId == status.Trim());
        else if (!anyStatus)
        {
            var shown = db.OrderStatuses.Where(s => s.Sequence >= first && s.Sequence <= last).Select(s => s.StatusId);
            jobs = jobs.Where(j => shown.Contains(j.JobStatusId!));
        }
        if (!string.IsNullOrWhiteSpace(q)) jobs = jobs.Where(j => j.JobId.ToString().Contains(q.Trim()));
        if (!string.IsNullOrWhiteSpace(product))
        {
            var text = product.Trim().ToLower();
            jobs = jobs.Where(j => (j.ProductId != null && j.ProductId.ToLower().Contains(text))
                || db.SubJobs.Any(s => s.JobId == j.JobId && s.ProductId.ToLower().Contains(text)));
        }

        var found = await jobs.OrderBy(j => j.JobId).ToListAsync();
        var ids = found.Select(j => j.JobId).ToList();
        var open = (await db.SubJobTasks.AsNoTracking()
                .Where(t => ids.Contains(t.JobId) && t.TaskStatusId != TaskStates.Completed).ToListAsync())
            .ToLookup(t => t.JobId);
        return found.Select(job =>
        {
            var first = open[job.JobId].OrderBy(t => t.ProcessSequence).ThenBy(t => t.StatusSequence).FirstOrDefault();
            return new JobListRow(job.JobId, job.Description, job.ProductId, job.Priority, first?.ProcessId, first?.TaskStatusId,
                job.JobStatusId, job.Customer, job.StartDate, job.DueDate);
        }).ToList();
    }

    public async Task<JobEntryDetail?> JobAsync(int jobId)
    {
        var job = await db.Jobs.AsNoTracking().SingleOrDefaultAsync(j => j.JobId == jobId);
        // The laser view of the job has the lines and the average laser time; Job Entry adds its own lists.
        if (job is null || await laser.JobAsync(jobId) is not { } view) return null;

        var product = await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.ProductId == job.ProductId);
        var parts = await (
            from part in db.ProductsOnSheets
            join p in db.Products on part.ProductId equals p.ProductId
            where part.CutSheetId == job.CutSheetId
            orderby part.ProductId
            select new SheetPart(part.Quantity, part.ProductId, p.Description)).ToListAsync();
        var sheets = await (
            from part in db.ProductsOnSheets
            join sheet in db.CutSheets on part.CutSheetId equals sheet.CutSheetId
            where part.ProductId == job.ProductId
            orderby sheet.CutSheetId
            select new CutSheetChoice(sheet.CutSheetId, sheet.Description)).ToListAsync();
        var lasers = await db.CutSheetFiles.Where(f => f.CutSheetId == job.CutSheetId).OrderBy(f => f.LaserId)
            .Select(f => f.LaserId).ToListAsync();

        var facts = await JobRelease.FactsAsync(db, job);
        var release = JobRelease.Check(job, facts);
        var sheetsNeeded = JobRelease.SheetsNeeded(job.QuantityOrdered, facts.PartsPerSheet);
        List<string> actions = [JobActions.Update];
        if (!facts.HasLines) actions.Add(JobActions.ChangePart);
        if (release is null) actions.Add(JobActions.Release);
        actions.AddRange(JobStatusRules.Actions(job));

        return new JobEntryDetail(
            job.JobId, job.RowVersion, job.JobStatusId, job.StartDate, job.Customer, job.Description, job.ShippingId,
            job.Priority, job.DueDate, job.ProductId, product?.Description, product?.ImageFileId, job.QuantityOrdered,
            job.CutSheetId, view.CutSheetDescription, view.CutSheetImageFileId, job.LaserId, facts.PartsPerSheet, sheetsNeeded,
            view.LaserTimePerSheetSeconds, sheetsNeeded * view.LaserTimePerSheetSeconds, parts, view.Lines, sheets, lasers,
            actions, facts.HasLines ? null : release?.Detail);
    }

    /// <summary>One job as the Master Job Queue shows it (UI-01).</summary>
    public async Task<MasterJobDetail?> MasterJobAsync(int jobId)
    {
        var job = await db.Jobs.AsNoTracking().SingleOrDefaultAsync(j => j.JobId == jobId);
        if (job is null) return null;
        var lines = await (
            from line in db.SubJobs
            join product in db.Products on line.ProductId equals product.ProductId
            where line.JobId == jobId
            orderby line.ProductId
            select new MasterLine(line.PartQuantity, line.ProductId, product.Description, line.PartsShipped, product.ImageFileId)).ToListAsync();
        // BR-STATION-08: the "Completed" pseudo-process is not a task of the screen.
        var tasks = await (
            from task in db.SubJobTasks
            join product in db.Products on task.ProductId equals product.ProductId
            where task.JobId == jobId && task.ProcessId != Process.CompletedMarker
            orderby task.ProductId, task.ProcessSequence, task.StatusSequence
            select new JobTask(task.ProductId, product.Description, task.ProcessId, task.TaskStatusId)).ToListAsync();
        List<string> actions = [JobActions.Update, .. JobStatusRules.Actions(job)];
        return new MasterJobDetail(job.JobId, job.RowVersion, job.JobStatusId, job.Customer, job.Description, job.ShippingId,
            job.Priority, job.DueDate, job.StartDate, job.ProductId, job.QuantityOrdered, job.CutSheetId, job.LaserId,
            job.CancelReason, lines, tasks, actions);
    }

    public async Task<JobEntryChoices> ChoicesAsync() => new(
        await db.Products.Where(p => p.Active).OrderBy(p => p.ProductId).Select(p => new ProductChoice(p.ProductId, p.Description)).ToListAsync(),
        await db.Shippings.Where(s => s.Active).OrderBy(s => s.ShippingId).Select(s => s.ShippingId).ToListAsync(),
        [1, 2, 3]);
}
