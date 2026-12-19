using System.Net.Http.Json;
using BadIdea.Contracts;

namespace BadIdea.Client;

/// <summary>The server refused a correction of a time record. The message is the reason.</summary>
public class TimeRefusedException(string message, string code) : Exception(message)
{
    public string Code => code;
}

/// <summary>The calls of the time editor (OP-TIME-01, #10).</summary>
public sealed partial class ShopClient
{
    /// <summary>PATCH /time-entries/{id}: the answer is the task with its records, average and estimate as they are now.</summary>
    public Task<StationTask> EditTaskTimeAsync(long id, TimeEntryEdit edit) => PatchTimeAsync<StationTask>($"time-entries/{id}", edit);

    /// <summary>PATCH /laser-runs/{id}: the answer is the job with its laser runs as they are now.</summary>
    public Task<JobDetail> EditLaserRunAsync(long id, TimeEntryEdit edit) => PatchTimeAsync<JobDetail>($"laser-runs/{id}", edit);

    private async Task<T> PatchTimeAsync<T>(string path, TimeEntryEdit edit)
    {
        using var response = await _http.PatchAsJsonAsync($"{ApiRoutes.Base}/{path}", edit, ApiJson.Options);
        if (response.IsSuccessStatusCode)
            return (await response.Content.ReadFromJsonAsync<T>(ApiJson.Options))!;
        if (response.Content.Headers.ContentType?.MediaType == "application/problem+json")
        {
            var problem = await response.Content.ReadFromJsonAsync<ApiProblem<System.Text.Json.JsonElement?>>(ApiJson.Options);
            throw new TimeRefusedException(problem?.Detail ?? "The server refused the request.", problem?.Code ?? "");
        }
        throw new HttpRequestException($"The server gave the status {(int)response.StatusCode}.");
    }
}
