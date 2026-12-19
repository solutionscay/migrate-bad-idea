using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Laser;

public static class LaserEndpoints
{
    public static void MapLaserApi(this WebApplication app)
    {
        var api = app.MapGroup(ApiRoutes.Base);

        api.MapGet("/laser-queue", (LaserQueries queries, string? status, string? q, string? product,
                [Microsoft.AspNetCore.Mvc.FromQuery(Name = "laser_id")] string? laserId,
                [Microsoft.AspNetCore.Mvc.FromQuery(Name = "show_completed")] bool? showCompleted) =>
            queries.QueueAsync(status, q, product, laserId, showCompleted ?? false));

        api.MapGet("/jobs/{jobId:int}", async (int jobId, LaserQueries queries) =>
            await queries.JobAsync(jobId) ?? throw JobNotFound(jobId));

        api.MapGet("/jobs/{jobId:int}/laser-runs", async (int jobId, LaserQueries queries, ShopDb db) =>
            await db.Jobs.AnyAsync(j => j.JobId == jobId) ? await queries.RunsAsync(jobId) : throw JobNotFound(jobId));

        foreach (var action in new[] { LaserActions.Start, LaserActions.Resume, LaserActions.Pause, LaserActions.Complete })
            api.MapPost($"/jobs/{{jobId:int}}/laser/{action}", (int jobId, LaserCommand command, LaserCommands commands,
                    LaserQueries queries, ILogger<LaserCommands> log) =>
                RunAsync(action, jobId, command, commands, queries, log));

        api.MapGet("/lookups/operators", (ShopDb db) =>
            db.AppUsers.Where(u => u.Active).OrderBy(u => u.Id).Select(u => new Operator(u.Id, u.DisplayName)).ToListAsync());

        api.MapGet("/lookups/order-statuses", (ShopDb db) =>
            db.OrderStatuses.OrderBy(s => s.Sequence).Select(s => s.StatusId).ToListAsync());

        api.MapGet("/files/{id:long}", async (long id, ShopDb db) =>
            await db.StoredFiles.FindAsync(id) is { } file
                ? Results.File(file.Content, file.ContentType, file.Filename)
                : throw Refusals.NotFound($"File {id} does not exist."));
    }

    private static async Task<JobDetail> RunAsync(string action, int jobId, LaserCommand command, LaserCommands commands,
        LaserQueries queries, ILogger log)
    {
        try
        {
            await commands.RunAsync(action, jobId, command);
        }
        catch (RefusedException e) when (e.Status == StatusCodes.Status409Conflict)
        {
            e.Current = await queries.JobAsync(jobId); // the screen shows the job as it is now
            throw;
        }
        log.LogInformation("Job {JobId} {Action}: done by operator {OperatorId}.", jobId, action, command.OperatorId);
        var job = (await queries.JobAsync(jobId))!;
        return action == LaserActions.Complete ? job with { PrintOffer = PrintOffer.For(jobId) } : job; // D-13, one offer
    }

    private static RefusedException JobNotFound(int jobId) => Refusals.NotFound($"Job {jobId} does not exist.");
}
