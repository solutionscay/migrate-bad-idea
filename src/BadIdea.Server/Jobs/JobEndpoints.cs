using BadIdea.Contracts;
using BadIdea.Server.Api;
using Microsoft.AspNetCore.Mvc;

namespace BadIdea.Server.Jobs;

/// <summary>The API of Job Entry. A refusal of a command (409, 422) carries the job as it is now in "current".</summary>
public static class JobEndpoints
{
    public const string EntryView = "entry";

    public static void MapJobApi(this WebApplication app)
    {
        var api = app.MapGroup(ApiRoutes.Base);

        api.MapGet("/jobs", (JobQueries queries, string? view, string? status, string? q, string? product,
                [FromQuery(Name = "any_status")] bool? anyStatus) =>
            view == EntryView
                ? queries.ListAsync(status, anyStatus ?? false, q, product)
                : throw Refusals.BadRequest($"The list needs view={EntryView}."));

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
