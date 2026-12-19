using System.Net.Http.Json;
using BadIdea.Contracts;

namespace BadIdea.Client;

/// <summary>The server refused a station command. The message is the reason; Current is the task as it is now.</summary>
public class TaskRefusedException(string message, StationTask? current) : Exception(message)
{
    public StationTask? Current => current;
}

/// <summary>The calls of the station queues (OP-STATION-01 to OP-STATION-04).</summary>
public sealed partial class ShopClient
{
    /// <summary>The full queue of a station. The screen filters it.</summary>
    public Task<List<StationQueueRow>> StationQueueAsync(string station, bool showCompleted) =>
        GetAsync<List<StationQueueRow>>($"stations/{Stations.Key(station)}/queue?show_completed={(showCompleted ? "true" : "false")}");

    public Task<StationTask> StationTaskAsync(long taskId) => GetAsync<StationTask>($"tasks/{taskId}");

    public async Task<StationTask> RunTaskAsync(string action, long taskId, TaskCommand command)
    {
        using var response = await _http.PostAsJsonAsync($"{ApiRoutes.Base}/tasks/{taskId}/{action}", command, ApiJson.Options);
        if (response.IsSuccessStatusCode)
            return (await response.Content.ReadFromJsonAsync<StationTask>(ApiJson.Options))!;
        if (response.Content.Headers.ContentType?.MediaType == "application/problem+json")
        {
            var problem = await response.Content.ReadFromJsonAsync<ApiProblem<StationTask>>(ApiJson.Options);
            throw new TaskRefusedException(problem?.Detail ?? "The server refused the request.", problem?.Current);
        }
        throw new HttpRequestException($"The server gave the status {(int)response.StatusCode}.");
    }
}
