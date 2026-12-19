using BadIdea.Contracts;
using BadIdea.Server.Api;
using Microsoft.AspNetCore.Mvc;

namespace BadIdea.Server.Jobs;

/// <summary>
/// The API of Job Entry and of the Master Job Queue. A refusal of a command (409, 422) carries the job as it is now in
/// "current".
/// </summary>
public static class JobEndpoints
{
    public const string EntryView = "entry";
    public const string MasterView = "master";

    public static void MapJobApi(this WebApplication app)
    {
        var api = app.MapGroup(ApiRoutes.Base);

        api.MapGet("/jobs", (JobQueries queries, string? view, string? status, string? q, string? product,
                [FromQuery(Name = "any_status")] bool? anyStatus) =>
            view switch
            {
                EntryView => queries.ListAsync(status, anyStatus ?? false, q, product),
                MasterView => queries.MasterListAsync(status, anyStatus ?? false, q, product),
                _ => throw Refusals.BadRequest($"The list needs view={EntryView} or view={MasterView}."),
            });

        api.MapGet("/jobs/entry-choices", (JobQueries queries) => queries.ChoicesAsync());

        api.MapGet("/jobs/{jobId:int}/entry", async (int jobId, JobQueries queries) =>
            await queries.JobAsync(jobId) ?? throw Refusals.NotFound($"Job {jobId} does not exist."));

        api.MapPost("/jobs", async (JobFields fields, JobCommands commands, JobQueries queries, ILogger<JobCommands> log) =>
        {
            var jobId = await commands.CreateAsync(fields);
            log.LogInformation("Job {JobId} created.", jobId);
            return Results.Created($"{ApiRoutes.Base}/jobs/{jobId}/entry", await queries.JobAsync(jobId));
        });

        api.MapPatch("/jobs/{jobId:int}", (int jobId, JobFields fields, JobCommands commands, JobQueries queries, ILogger<JobCommands> log) =>
            RunAsync(jobId, queries, async () =>
            {
                await commands.UpdateAsync(jobId, fields);
                log.LogInformation("Job {JobId} updated.", jobId);
            }));

        api.MapPost("/jobs/{jobId:int}/release", (int jobId, ReleaseCommand command, JobCommands commands, JobQueries queries,
                ILogger<JobCommands> log) =>
            RunAsync(jobId, queries, async () =>
            {
                var lines = await commands.ReleaseAsync(jobId, command);
                log.LogInformation("Job {JobId} released with {Lines} lines.", jobId, lines);
            }));
    }

    /// <summary>The Master Job Queue and the status commands of all screens (OP-JOB-04, OP-JOB-05).</summary>
    public static void MapJobStatusApi(this WebApplication app)
    {
        var api = app.MapGroup(ApiRoutes.Base);

        api.MapGet("/jobs/{jobId:int}/master", async (int jobId, JobQueries queries) =>
            await queries.MasterJobAsync(jobId) ?? throw Refusals.NotFound($"Job {jobId} does not exist."));

        api.MapGet("/lookups/job-status-transitions", (string? screen, JobStatusCommands commands) => commands.ChoicesAsync(screen));

        api.MapPost("/jobs/{jobId:int}/status", (int jobId, StatusCommand command, JobStatusCommands commands, JobQueries queries,
                ILogger<JobStatusCommands> log) =>
            RunMasterAsync(jobId, queries, async () =>
            {
                await commands.ChangeAsync(jobId, command);
                log.LogInformation("Job {JobId}: status {Status} on screen {Screen}.", jobId, command.Status, command.Screen);
            }));

        api.MapPost("/jobs/{jobId:int}/cancel", (int jobId, CancelCommand command, JobStatusCommands commands, JobQueries queries,
                ILogger<JobStatusCommands> log) =>
            RunMasterAsync(jobId, queries, async () =>
            {
                await commands.CancelAsync(jobId, command);
                log.LogInformation("Job {JobId} canceled.", jobId);
            }));
    }

    private static async Task<MasterJobDetail> RunMasterAsync(int jobId, JobQueries queries, Func<Task> command)
    {
        try
        {
            await command();
        }
        catch (RefusedException e) when (e.Status is StatusCodes.Status409Conflict or StatusCodes.Status422UnprocessableEntity)
        {
            e.Current = await queries.MasterJobAsync(jobId);
            throw;
        }
        return (await queries.MasterJobAsync(jobId))!;
    }

    private static async Task<JobEntryDetail> RunAsync(int jobId, JobQueries queries, Func<Task> command)
    {
        try
        {
            await command();
        }
        catch (RefusedException e) when (e.Status is StatusCodes.Status409Conflict or StatusCodes.Status422UnprocessableEntity)
        {
            e.Current = await queries.JobAsync(jobId); // the screen shows the job as it is now
            throw;
        }
        return (await queries.JobAsync(jobId))!;
    }
}
