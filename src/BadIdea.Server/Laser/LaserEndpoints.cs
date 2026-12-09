using BadIdea.Contracts;
using BadIdea.Server.Data;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Laser;

/// <summary>Sends <see cref="QueueChanged"/> to all clients after each commit. Clients send nothing through it.</summary>
public class EventsHub : Hub;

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
            await queries.JobAsync(jobId) is { } job ? Results.Ok(job) : JobNotFound(jobId));

        api.MapGet("/jobs/{jobId:int}/laser-runs", async (int jobId, LaserQueries queries, ShopDb db) =>
            await db.Jobs.AnyAsync(j => j.JobId == jobId) ? Results.Ok(await queries.RunsAsync(jobId)) : JobNotFound(jobId));

        foreach (var action in new[] { LaserActions.Start, LaserActions.Resume, LaserActions.Pause, LaserActions.Complete })
            api.MapPost($"/jobs/{{jobId:int}}/laser/{action}", (int jobId, LaserCommand command, LaserCommands commands,
                    ShopDb db, LaserQueries queries, IHubContext<EventsHub> hub, ILogger<LaserCommands> log) =>
                RunAsync(action, jobId, command, commands, db, queries, hub, log));

        api.MapGet("/lookups/operators", (ShopDb db) =>
            db.AppUsers.Where(u => u.Active).OrderBy(u => u.Id).Select(u => new Operator(u.Id, u.DisplayName)).ToListAsync());

        api.MapGet("/lookups/order-statuses", (ShopDb db) =>
            db.OrderStatuses.OrderBy(s => s.Sequence).Select(s => s.StatusId).ToListAsync());

        api.MapGet("/files/{id:long}", async (long id, ShopDb db) =>
            await db.StoredFiles.FindAsync(id) is { } file
                ? Results.File(file.Content, file.ContentType, file.Filename)
                : Problem(404, ErrorCodes.NotFound, $"File {id} does not exist.", null));
    }

    private static async Task<IResult> RunAsync(string action, int jobId, LaserCommand command, LaserCommands commands,
        ShopDb db, LaserQueries queries, IHubContext<EventsHub> hub, ILogger log)
    {
        try
        {
            await commands.RunAsync(action, jobId, command);
        }
        catch (RefusedException e)
        {
            log.LogInformation("Job {JobId} {Action}: refused, {Code}.", jobId, action, e.Code);
            db.ChangeTracker.Clear();
            return Problem(e.Status, e.Code, e.Detail, await queries.JobAsync(jobId));
        }
        log.LogInformation("Job {JobId} {Action}: done by operator {OperatorId}.", jobId, action, command.OperatorId);
        await hub.Clients.All.SendAsync(ApiRoutes.QueueChanged, new QueueChanged("laser", jobId));
        return Results.Ok(await queries.JobAsync(jobId));
    }

    private static IResult JobNotFound(int jobId) =>
        Problem(404, ErrorCodes.NotFound, $"Job {jobId} does not exist.", null);

    private static IResult Problem(int status, string code, string detail, JobDetail? current) =>
        Results.Json(new ApiProblem(status, "The server refused the request.", code, detail, current),
            ApiJson.Options, "application/problem+json", status);
}
