using System.Net.Http.Json;
using BadIdea.Contracts;

namespace BadIdea.Client;

/// <summary>The server refused a job command. The message is the reason, for the person; Current is the job as it is now.</summary>
public class JobRefusedException(string message, string code, JobEntryDetail? current, IReadOnlyList<FieldError>? errors)
    : Exception(message)
{
    public string Code => code;
    public JobEntryDetail? Current => current;
    public IReadOnlyList<FieldError> Errors => errors ?? [];
}

/// <summary>The calls of Job Entry (OP-JOB-01 to OP-JOB-03, OP-JOB-07).</summary>
public sealed partial class ShopClient
{
    /// <param name="status">An exact status, or null for the default list (Entry and In Queue).</param>
    /// <param name="anyStatus">All jobs, when no status is given.</param>
    public Task<List<JobListRow>> JobListAsync(string? status, bool anyStatus, string? jobId, string? product)
    {
        var query = $"jobs?view=entry&any_status={(anyStatus ? "true" : "false")}";
        if (!string.IsNullOrWhiteSpace(status)) query += "&status=" + Uri.EscapeDataString(status);
        if (!string.IsNullOrWhiteSpace(jobId)) query += "&q=" + Uri.EscapeDataString(jobId.Trim());
        if (!string.IsNullOrWhiteSpace(product)) query += "&product=" + Uri.EscapeDataString(product.Trim());
        return GetAsync<List<JobListRow>>(query);
    }

    public Task<JobEntryDetail> JobEntryAsync(int jobId) => GetAsync<JobEntryDetail>($"jobs/{jobId}/entry");

    public Task<JobEntryChoices> JobEntryChoicesAsync() => GetAsync<JobEntryChoices>("jobs/entry-choices");

    public Task<JobEntryDetail> CreateJobAsync(JobFields fields) =>
        SendJobAsync(_http.PostAsJsonAsync($"{ApiRoutes.Base}/jobs", fields, ApiJson.Options));

    public Task<JobEntryDetail> UpdateJobAsync(int jobId, JobFields fields) =>
        SendJobAsync(_http.PatchAsJsonAsync($"{ApiRoutes.Base}/jobs/{jobId}", fields, ApiJson.Options));

    public Task<JobEntryDetail> ReleaseJobAsync(int jobId, int version) =>
        SendJobAsync(_http.PostAsJsonAsync($"{ApiRoutes.Base}/jobs/{jobId}/release", new ReleaseCommand(version), ApiJson.Options));

    private static async Task<JobEntryDetail> SendJobAsync(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        if (response.IsSuccessStatusCode)
            return (await response.Content.ReadFromJsonAsync<JobEntryDetail>(ApiJson.Options))!;
        if (response.Content.Headers.ContentType?.MediaType == "application/problem+json")
        {
            var problem = await response.Content.ReadFromJsonAsync<ApiProblem<JobEntryDetail>>(ApiJson.Options);
            throw new JobRefusedException(problem?.Detail ?? "The server refused the request.", problem?.Code ?? "",
                problem?.Current, problem?.Errors);
        }
        throw new HttpRequestException($"The server gave the status {(int)response.StatusCode}.");
    }
}
