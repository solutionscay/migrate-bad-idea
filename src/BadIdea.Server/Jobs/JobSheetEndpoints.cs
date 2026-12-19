using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Jobs;

/// <summary>OP-SYS-01 (A#28): the job sheet of layout 162. All roles may read it (AP-09); this demo has no sign-in.</summary>
public static class JobSheetEndpoints
{
    public static void MapJobSheetApi(this WebApplication app)
    {
        app.MapGroup(ApiRoutes.Base).MapGet("/jobs/{jobId:int}/sheet", async (int jobId, ShopDb db) =>
            await SheetAsync(db, jobId) ?? throw Refusals.NotFound($"Job {jobId} does not exist."));
    }

    /// <summary>The sheet as the database has it now. One read transaction, so the parts of the sheet agree.</summary>
    public static async Task<JobSheet?> SheetAsync(ShopDb db, int jobId)
    {
        await using var read = await db.Database.BeginTransactionAsync();
        var job = await db.Jobs.AsNoTracking().SingleOrDefaultAsync(j => j.JobId == jobId);
        if (job is null) return null;
        var product = job.ProductId is null ? null : await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.ProductId == job.ProductId);
        var lines = await (
            from line in db.SubJobs
            join part in db.Products on line.ProductId equals part.ProductId
            where line.JobId == jobId
            orderby line.ProductId
            select new JobLine(line.PartQuantity, line.ProductId, part.Description, line.PartsShipped)).ToListAsync();
        // BR-SYS-03: the filter of portal 152, the tasks of the ordered part without the "Completed" pseudo-process.
        var tasks = await db.SubJobTasks
            .Where(t => t.JobId == jobId && t.ProductId == job.ProductId && t.ProcessId != Process.CompletedMarker)
            .OrderBy(t => t.ProductId).ThenBy(t => t.ProcessSequence).ThenBy(t => t.StatusSequence)
            .Select(t => new JobSheetTask(t.ProductId, t.ProcessId, t.TaskStatusId, t.ScheduleDate)).ToListAsync();
        return new JobSheet(job.JobId, job.JobStatusId, job.Customer, job.Description, job.ShippingId, job.Priority, job.DueDate,
            job.StartDate, job.QuantityOrdered, job.ProductId, product?.Description, product?.ImageFileId, lines, tasks);
    }
}
