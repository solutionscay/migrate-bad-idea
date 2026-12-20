using System.Net.Http.Json;
using BadIdea.Contracts;

namespace BadIdea.Client;

/// <summary>The server refused a schedule edit. The message is the reason; Current is the record as it is now (a 409).</summary>
public class ScheduleRefusedException(string message, string code, object? current) : Exception(message)
{
    public string Code => code;
    public object? Current => current;
}

/// <summary>The calls of scheduling (OP-SCHED-01 to OP-SCHED-03, #11).</summary>
public sealed partial class ShopClient
{
    /// <summary>The shop's day (#11): the date in the server's time zone, or in Shop:TimeZone.</summary>
    public Task<ShopDay> ShopDayAsync() => GetAsync<ShopDay>("shop/day");

    public Task<ScheduleDay> LaserDayAsync(DateOnly date, string laserId) =>
        GetAsync<ScheduleDay>($"schedule/laser?date={date:yyyy-MM-dd}&laser_id={Uri.EscapeDataString(laserId)}");

    public Task<ScheduleDay> StationDayAsync(string station, DateOnly date) =>
        GetAsync<ScheduleDay>($"schedule/stations/{Stations.Key(station)}?date={date:yyyy-MM-dd}");

    /// <summary>All lasers (vlLaserAll), for the day picker.</summary>
    public Task<List<string>> LasersAsync() => GetAsync<List<string>>("lookups/lasers");

    /// <summary>The lasers with a program file for the cut sheet (vlLaserAvailable, BR-JOB-04).</summary>
    public Task<List<string>> LasersForCutSheetAsync(string cutSheetId) =>
        GetAsync<List<string>>($"lookups/lasers-for-cut-sheet?cut_sheet_id={Uri.EscapeDataString(cutSheetId)}");

    /// <summary>PATCH /jobs/{id}/laser-schedule: the answer is the job as the laser screens show it.</summary>
    public Task<JobDetail> SetLaserScheduleAsync(int jobId, LaserScheduleEdit edit) =>
        PatchScheduleAsync<JobDetail>($"jobs/{jobId}/laser-schedule", edit);

    /// <summary>PATCH /tasks/{id}/schedule: the answer is the task as the station screens show it.</summary>
    public Task<StationTask> SetTaskScheduleAsync(long taskId, TaskScheduleEdit edit) =>
        PatchScheduleAsync<StationTask>($"tasks/{taskId}/schedule", edit);

    private async Task<T> PatchScheduleAsync<T>(string path, object edit) where T : class
    {
        using var response = await _http.PatchAsJsonAsync($"{ApiRoutes.Base}/{path}", edit, ApiJson.Options);
        if (response.IsSuccessStatusCode)
            return (await response.Content.ReadFromJsonAsync<T>(ApiJson.Options))!;
        if (response.Content.Headers.ContentType?.MediaType == "application/problem+json")
        {
            var problem = await response.Content.ReadFromJsonAsync<ApiProblem<T>>(ApiJson.Options);
            throw new ScheduleRefusedException(problem?.Detail ?? "The server refused the request.", problem?.Code ?? "", problem?.Current);
        }
        throw new HttpRequestException($"The server gave the status {(int)response.StatusCode}.");
    }
}
