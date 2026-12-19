using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Jobs;

/// <summary>What the release guards read about a job.</summary>
/// <param name="StatusSequence">The sequence of the job status, null when the job has no known status.</param>
/// <param name="PartsPerSheet">The number of the job's product on its cut sheet (product_on_sheet.quantity).</param>
public record ReleaseFacts(bool HasLines, int? StatusSequence, int? PartsPerSheet);

/// <summary>
/// The release of a job, "Move To Job Queue" (OP-JOB-03, BR-JOB-03, BR-JOB-05 to BR-JOB-07). The release command and
/// the load of the demo jobs both use this code. It writes into the transaction of its caller: the command runs it in
/// <see cref="CommandRunner"/>, the load in its own transaction, so an error in the middle leaves nothing.
/// </summary>
public static class JobRelease
{
    /// <summary>The status sequences from which a job can be released: Entry (0) and In Queue (1) (BR-JOB-07, D-02).</summary>
    public const int FirstReleaseSequence = 0, LastReleaseSequence = 1;

    /// <summary>BR-JOB-03: quantity ordered / parts on each sheet, rounded up. Null without a value: then there is no release.</summary>
    public static int? SheetsNeeded(int? quantity, int? partsPerSheet) =>
        quantity is > 0 && partsPerSheet is > 0 ? (int)Math.Ceiling(quantity.Value / (double)partsPerSheet.Value) : null;

    public static async Task<ReleaseFacts> FactsAsync(ShopDb db, Job job) => new(
        await db.SubJobs.AnyAsync(s => s.JobId == job.JobId),
        await db.OrderStatuses.Where(s => s.StatusId == job.JobStatusId).Select(s => (int?)s.Sequence).SingleOrDefaultAsync(),
        await db.ProductsOnSheets.Where(p => p.CutSheetId == job.CutSheetId && p.ProductId == job.ProductId)
            .Select(p => p.Quantity).SingleOrDefaultAsync());

    /// <summary>
    /// The guards of the release, in this order: BR-JOB-07 (no lines, status Entry or In Queue), then BR-JOB-03
    /// (sheets needed). Null when the release is possible. The same check makes allowed_actions.
    /// </summary>
    public static RefusedException? Check(Job job, ReleaseFacts facts)
    {
        if (facts.HasLines)
            return Refusals.Conflict(JobErrorCodes.AlreadyReleased, $"Job {job.JobId} is already in the job queue. A job is released one time only.");
        if (facts.StatusSequence is not (>= FirstReleaseSequence and <= LastReleaseSequence))
            return Refusals.Conflict(ErrorCodes.InvalidJobState,
                $"Job {job.JobId} cannot go to the job queue: its status is \"{job.JobStatusId}\". Only a job in \"{JobStates.Entry}\" or \"{JobStates.InQueue}\" can.");
        if (SheetsNeeded(job.QuantityOrdered, facts.PartsPerSheet) is null)
            return new RefusedException(StatusCodes.Status422UnprocessableEntity, JobErrorCodes.SheetsNeededUnavailable,
                MissingValue(job, facts), [new FieldError(MissingField(job), "required")]);
        return null;
    }

    /// <summary>
    /// Releases the job: one line for each part on its cut sheet (BR-JOB-05, exact match on the cut sheet id), with
    /// quantity = sheets needed x the quantity of that part on the sheet; for each line a Laser task (Ready) and a task
    /// for each process of the part (Waiting) (BR-JOB-06); the job status becomes In Queue.
    /// </summary>
    /// <returns>The number of lines.</returns>
    public static async Task<int> ReleaseAsync(ShopDb db, Job job)
    {
        var facts = await FactsAsync(db, job);
        if (Check(job, facts) is { } refusal) throw refusal;
        var sheets = SheetsNeeded(job.QuantityOrdered, facts.PartsPerSheet)!.Value;

        var parts = await db.ProductsOnSheets.Where(p => p.CutSheetId == job.CutSheetId).OrderBy(p => p.ProductId).ToListAsync();
        var partIds = parts.Select(p => p.ProductId).ToList();
        var routing = (await db.ProductProcesses.Where(p => partIds.Contains(p.ProductId)).ToListAsync()).ToLookup(p => p.ProductId);
        var processes = await db.Processes.ToDictionaryAsync(p => p.ProcessId, p => p.Sequence);
        var statuses = await db.ProcessStatuses.ToDictionaryAsync(s => s.StatusId, s => s.Sequence);

        foreach (var part in parts)
        {
            db.Add(new SubJob
            {
                JobId = job.JobId, ProductId = part.ProductId,
                PartQuantity = sheets * part.Quantity, SheetQuantity = sheets, PartsShipped = 0,
            });
            db.Add(NewTask(part.ProductId, Process.Laser, TaskStates.Ready));
            // The routing order is the sequence of the process (D-20). No "Completed" task: the line gets completed_at.
            db.AddRange(routing[part.ProductId].OrderBy(p => processes[p.ProcessId])
                .Select(p => NewTask(part.ProductId, p.ProcessId, TaskStates.Waiting)));
        }
        job.JobStatusId = JobStates.InQueue;
        await db.SaveChangesAsync();
        return parts.Count;

        SubJobTask NewTask(string productId, string process, string status) => new()
        {
            JobId = job.JobId, ProductId = productId, ProcessId = process,
            ProcessSequence = processes[process], TaskStatusId = status, StatusSequence = statuses[status],
        };
    }

    private static string MissingValue(Job job, ReleaseFacts facts) =>
        job.ProductId is null ? $"Job {job.JobId} has no product. Select a product first."
        : job.CutSheetId is null ? $"Job {job.JobId} has no cut sheet. Select a cut sheet first."
        : job.QuantityOrdered is not > 0 ? $"Job {job.JobId} has no order quantity. Type the quantity first."
        : facts.PartsPerSheet is null ? $"The sheets needed are unknown: product {job.ProductId} is not on cut sheet {job.CutSheetId}."
        : $"The sheets needed are unknown: cut sheet {job.CutSheetId} has no number of parts for product {job.ProductId}.";

    private static string MissingField(Job job) =>
        job.ProductId is null ? "product_id" : job.CutSheetId is null ? "cut_sheet_id" : job.QuantityOrdered is not > 0 ? "quantity_ordered" : "cut_sheet_id";
}
