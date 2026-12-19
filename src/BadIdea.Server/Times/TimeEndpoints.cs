using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using BadIdea.Server.Laser;
using BadIdea.Server.StationQueue;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Times;

public static class TimeEndpoints
{
    public static void MapTimeApi(this WebApplication app)
    {
        var api = app.MapGroup(ApiRoutes.Base);

        // OP-TIME-02 (A#50): the averages of a part, one for each station process.
        api.MapGet("/products/{productId}/averages", async (string productId, TimeQueries queries, ShopDb db) =>
            await db.Products.AnyAsync(p => p.ProductId == productId)
                ? await queries.AveragesAsync(productId)
                : throw Refusals.NotFound($"Part {productId} does not exist."));

        // OP-TIME-01 (A#48): the answer is the task with its time entries, average and estimate as they are now.
        api.MapPatch("/time-entries/{id:long}", async (long id, TimeEntryEdit edit, TimeCommands commands, StationQueries queries, ShopDb db) =>
        {
            try
            {
                await commands.EditTaskTimeAsync(id, edit);
            }
            catch (RefusedException e) when (e.Status == StatusCodes.Status409Conflict)
            {
                e.Current = await CurrentEntryAsync(id, db, queries);
                throw;
            }
            return await TaskOfEntryAsync(id, db, queries);
        });

        // OP-TIME-01 (A#49): the answer is the job with its laser runs as they are now.
        api.MapPatch("/laser-runs/{id:long}", async (long id, TimeEntryEdit edit, TimeCommands commands, LaserQueries queries, ShopDb db) =>
        {
            try
            {
                await commands.EditLaserRunAsync(id, edit);
            }
            catch (RefusedException e) when (e.Status == StatusCodes.Status409Conflict)
            {
                e.Current = (await RunsOfJobAsync(id, db, queries))?.SingleOrDefault(r => r.Id == id); // the run as it is now
                throw;
            }
            var jobId = await db.LaserRuns.Where(r => r.Id == id).Select(r => r.JobId).SingleAsync();
            return (await queries.JobAsync(jobId))!;
        });
    }

    private static async Task<TaskTimeEntry?> CurrentEntryAsync(long id, ShopDb db, StationQueries queries) =>
        (await TaskOfEntryAsync(id, db, queries)).Times.SingleOrDefault(t => t.Id == id);

    private static async Task<StationTask> TaskOfEntryAsync(long id, ShopDb db, StationQueries queries)
    {
        var entry = await db.TaskTimes.AsNoTracking().SingleAsync(t => t.Id == id);
        var taskId = await db.SubJobTasks
            .Where(t => t.JobId == entry.JobId && t.ProductId == entry.ProductId && t.ProcessId == entry.ProcessId)
            .Select(t => t.Id).SingleAsync();
        return (await queries.TaskAsync(taskId))!;
    }

    private static async Task<List<LaserRun>?> RunsOfJobAsync(long id, ShopDb db, LaserQueries queries)
    {
        var jobId = await db.LaserRuns.Where(r => r.Id == id).Select(r => (int?)r.JobId).SingleOrDefaultAsync();
        return jobId is { } job ? await queries.RunsAsync(job) : null;
    }
}
