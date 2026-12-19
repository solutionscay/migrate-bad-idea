using System.Net.Http.Json;
using BadIdea.Contracts;

namespace BadIdea.Client;

/// <summary>The server refused a status command. The message is the reason, for the person; Current is the job as it is now.</summary>
public class StatusRefusedException(string message, string code, MasterJobDetail? current, IReadOnlyList<FieldError>? errors)
    : Exception(message)
{
    public string Code => code;
    public MasterJobDetail? Current => current;
    public IReadOnlyList<FieldError> Errors => errors ?? [];
}

/// <summary>The calls of the Master Job Queue (OP-JOB-07 view master) and the status commands (OP-JOB-04, OP-JOB-05).</summary>
public sealed partial class ShopClient
{
    /// <param name="status">An exact status, or null for the default list (In Queue, Pending and In Progress).</param>
    /// <param name="anyStatus">All jobs, when no status is given.</param>
    public Task<List<JobListRow>> MasterJobListAsync(string? status, bool anyStatus, string? jobId, string? product)
    {
        var query = $"jobs?view=master&any_status={(anyStatus ? "true" : "false")}";
        if (!string.IsNullOrWhiteSpace(status)) query += "&status=" + Uri.EscapeDataString(status);
        if (!string.IsNullOrWhiteSpace(jobId)) query += "&q=" + Uri.EscapeDataString(jobId.Trim());
        if (!string.IsNullOrWhiteSpace(product)) query += "&product=" + Uri.EscapeDataString(product.Trim());
        return GetAsync<List<JobListRow>>(query);
    }

    public Task<MasterJobDetail> MasterJobAsync(int jobId) => GetAsync<MasterJobDetail>($"jobs/{jobId}/master");

    /// <summary>The status list of a screen (BR-JOB-10).</summary>
    public Task<List<string>> JobStatusChoicesAsync(string screen) =>
        GetAsync<List<string>>($"lookups/job-status-transitions?screen={Uri.EscapeDataString(screen)}");

    public Task<MasterJobDetail> ChangeJobStatusAsync(int jobId, StatusCommand command) =>
        SendStatusAsync(_http.PostAsJsonAsync($"{ApiRoutes.Base}/jobs/{jobId}/status", command, ApiJson.Options));

    public Task<MasterJobDetail> CancelJobAsync(int jobId, CancelCommand command) =>
        SendStatusAsync(_http.PostAsJsonAsync($"{ApiRoutes.Base}/jobs/{jobId}/cancel", command, ApiJson.Options));

    private static async Task<MasterJobDetail> SendStatusAsync(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        if (response.IsSuccessStatusCode)
            return (await response.Content.ReadFromJsonAsync<MasterJobDetail>(ApiJson.Options))!;
        if (response.Content.Headers.ContentType?.MediaType == "application/problem+json")
        {
            var problem = await response.Content.ReadFromJsonAsync<ApiProblem<MasterJobDetail>>(ApiJson.Options);
            throw new StatusRefusedException(problem?.Detail ?? "The server refused the request.", problem?.Code ?? "",
                problem?.Current, problem?.Errors);
        }
        throw new HttpRequestException($"The server gave the status {(int)response.StatusCode}.");
    }
}
