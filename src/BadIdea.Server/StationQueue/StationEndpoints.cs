using BadIdea.Contracts;
using BadIdea.Server.Api;

namespace BadIdea.Server.StationQueue;

public static class StationEndpoints
{
    public static void MapStationApi(this WebApplication app)
    {
        var api = app.MapGroup(ApiRoutes.Base);

        // OP-STATION-01 (A#35). The process is the name in the route: brake, weld, blast, tap or finishing.
        api.MapGet("/stations/{process}/queue", (string process, StationQueries queries, string? status, string? q, string? product,
                [Microsoft.AspNetCore.Mvc.FromQuery(Name = "show_completed")] bool? showCompleted) =>
            queries.QueueAsync(Stations.FromKey(process) ?? throw Refusals.NotFound($"There is no station \"{process}\"."),
                status, q, product, showCompleted ?? false));

        api.MapGet("/tasks/{taskId:long}", async (long taskId, StationQueries queries) =>
            await queries.TaskAsync(taskId) ?? throw TaskNotFound(taskId));

        // OP-STATION-02 to OP-STATION-04 (A#37 to A#40)
        foreach (var action in TaskActions.All)
            api.MapPost($"/tasks/{{taskId:long}}/{action}", (long taskId, TaskCommand command, StationCommands commands,
                    StationQueries queries, ILogger<StationCommands> log) =>
                RunAsync(action, taskId, command, commands, queries, log));
    }

    private static async Task<StationTask> RunAsync(string action, long taskId, TaskCommand command, StationCommands commands,
        StationQueries queries, ILogger log)
    {
        try
        {
            await commands.RunAsync(action, taskId, command);
        }
        catch (RefusedException e) when (e.Status == StatusCodes.Status409Conflict)
        {
            e.Current = await queries.TaskAsync(taskId); // the screen shows the task as it is now
            throw;
        }
        log.LogInformation("Task {TaskId} {Action}: done by operator {OperatorId}.", taskId, action, command.OperatorId);
        var task = (await queries.TaskAsync(taskId))!;
        return action == TaskActions.Complete ? task with { PrintOffer = PrintOffer.For(task.JobId) } : task; // D-13, one offer
    }

    private static RefusedException TaskNotFound(long taskId) => Refusals.NotFound($"Task {taskId} does not exist.");
}
