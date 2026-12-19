using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BadIdea.Contracts;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Tests;

/// <summary>
/// The job sheet (OP-SYS-01, A#28, UI-11) and the print offer after Complete (BR-SYS-02, D-13). In the export, job 1006
/// orders part BRENT and has four lines: BRENT, BRENT2, KC0012 and KC0016.
/// </summary>
public sealed class JobSheetTests : IDisposable
{
    private readonly TestHost _server = new();

    public void Dispose() => _server.Dispose();

    /// <summary>T-05-16: the sheet has exactly the fields of layout 162, no cost or price field.</summary>
    [Fact]
    public async Task The_sheet_has_exactly_the_fields_of_layout_162()
    {
        using var json = JsonDocument.Parse(await _server.Http.GetStringAsync("/api/v1/jobs/1006/sheet"));
        var sheet = json.RootElement;
        Assert.Equal(
            ["customer", "description", "due_date", "job_id", "job_status_id", "lines", "priority", "product_description",
             "product_id", "product_image_file_id", "quantity_ordered", "shipping_id", "start_date", "tasks"],
            Names(sheet));
        Assert.Equal(["part_quantity", "parts_shipped", "product_description", "product_id"], Names(sheet.GetProperty("lines")[0]));
        Assert.Equal(["process_id", "product_id", "schedule_date", "task_status_id"], Names(sheet.GetProperty("tasks")[0]));
        Assert.DoesNotContain("cost", sheet.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("price", sheet.GetRawText(), StringComparison.OrdinalIgnoreCase);

        var read = (await Sheet(1006))!;
        var job = _server.Scoped(db => db.Jobs.Single(j => j.JobId == 1006));
        var part = _server.Scoped(db => db.Products.Single(p => p.ProductId == "BRENT"));
        Assert.Equal((1006, job.JobStatusId, job.Customer, job.Description, job.ShippingId, job.Priority, job.DueDate, job.StartDate, job.QuantityOrdered),
            (read.JobId, read.JobStatusId, read.Customer, read.Description, read.ShippingId, read.Priority, read.DueDate, read.StartDate, read.QuantityOrdered));
        Assert.Equal(("BRENT", part.Description, part.ImageFileId), (read.ProductId, read.ProductDescription, read.ProductImageFileId));
        Assert.NotNull(read.ProductImageFileId);
        Assert.Equal(["BRENT", "BRENT2", "KC0012", "KC0016"], read.Lines.Select(l => l.ProductId));
        Assert.Equal(_server.Scoped(db => db.SubJobs.Single(l => l.JobId == 1006 && l.ProductId == "KC0016")).PartQuantity, read.Lines[3].PartQuantity);
    }

    /// <summary>
    /// BR-SYS-03 and T-07-35: the tasks of the ordered part only (the filter of portal 152), without the "Completed"
    /// pseudo-task, in the order of the process.
    /// </summary>
    [Fact]
    public async Task The_tasks_are_those_of_the_ordered_part_without_the_Completed_pseudo_task()
    {
        // The load removes the pseudo-tasks (#9). One that is still in a database must not show.
        await _server.WithDbAsync(async db =>
        {
            db.SubJobTasks.Add(new SubJobTask
            {
                JobId = 1006, ProductId = "BRENT", ProcessId = Process.CompletedMarker, ProcessSequence = 8, TaskStatusId = TaskStates.Waiting,
            });
            await db.SaveChangesAsync();
        });
        var sheet = (await Sheet(1006))!;
        var expected = _server.Scoped(db => db.SubJobTasks
            .Where(t => t.JobId == 1006 && t.ProductId == "BRENT" && t.ProcessId != Process.CompletedMarker)
            .OrderBy(t => t.ProcessSequence).ThenBy(t => t.StatusSequence).Select(t => t.ProcessId).ToList());
        Assert.NotEmpty(expected);
        Assert.Equal(expected, sheet.Tasks.Select(t => t.ProcessId));
        Assert.All(sheet.Tasks, t => Assert.Equal("BRENT", t.ProductId));
        Assert.DoesNotContain(sheet.Tasks, t => t.ProcessId == Process.CompletedMarker);
        // The other lines have tasks too; they are not on the sheet.
        Assert.True(_server.Scoped(db => db.SubJobTasks.Any(t => t.JobId == 1006 && t.ProductId == "BRENT2")));
    }

    /// <summary>The sheet comes from the database at the moment of the request; an unknown job is 404.</summary>
    [Fact]
    public async Task The_sheet_has_the_data_of_the_moment_and_an_unknown_job_is_not_found()
    {
        Assert.Equal(1, (await Sheet(1006))!.Priority);
        await _server.WithDbAsync(async db =>
        {
            var job = await db.Jobs.SingleAsync(j => j.JobId == 1006);
            (job.Priority, job.Customer) = (3, "Changed Customer");
            await db.SaveChangesAsync();
        });
        var sheet = (await Sheet(1006))!;
        Assert.Equal((3, "Changed Customer"), (sheet.Priority, sheet.Customer));

        var missing = await _server.Http.GetAsync("/api/v1/jobs/99999/sheet");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        var problem = await missing.Content.ReadFromJsonAsync<ApiProblem<object>>(ApiJson.Options);
        Assert.Equal((ErrorCodes.NotFound, "Job 99999 does not exist."), (problem!.Code, problem.Detail));
    }

    /// <summary>
    /// T-07-35 and BR-SYS-02: a laser Complete answers with one print offer for its job; Start and a refused Complete
    /// have none. The server never prints.
    /// </summary>
    [Fact]
    public async Task A_laser_Complete_offers_the_sheet_of_its_job_one_time()
    {
        var started = await RunLaser(1018, LaserActions.Start);
        Assert.Null(started.PrintOffer);
        using (var raw = JsonDocument.Parse(await (await PostLaser(1018, LaserActions.Pause, started.Version)).Content.ReadAsStringAsync()))
            Assert.Equal(JsonValueKind.Null, raw.RootElement.GetProperty("print_offer").ValueKind);
        await RunLaser(1018, LaserActions.Resume);

        var response = await PostLaser(1018, LaserActions.Complete, (await Job(1018)).Version);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using (var raw = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
        {
            var offer = raw.RootElement.GetProperty("print_offer");
            Assert.Equal((1018, "/api/v1/jobs/1018/sheet"), (offer.GetProperty("job_id").GetInt32(), offer.GetProperty("href").GetString()));
        }
        // The offer is in the answer to the command only: a read of the job has none.
        Assert.Null((await Job(1018)).PrintOffer);
        Assert.Equal(HttpStatusCode.OK, (await _server.Http.GetAsync("/api/v1/jobs/1018/sheet")).StatusCode);

        var again = await PostLaser(1018, LaserActions.Complete, (await Job(1018)).Version);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        var problem = await again.Content.ReadFromJsonAsync<ApiProblem<JobDetail>>(ApiJson.Options);
        Assert.Null(problem!.Current!.PrintOffer);
    }

    /// <summary>T-07-24, T-07-35: a station Complete answers with one print offer for the job of the task.</summary>
    [Fact]
    public async Task A_station_Complete_offers_the_sheet_of_the_job_of_the_task()
    {
        var taskId = _server.Scoped(db => db.SubJobTasks.Single(t => t.JobId == 1006 && t.ProductId == "BRENT" && t.ProcessId == "Finishing").Id);
        var started = await RunTask(taskId, TaskActions.Start);
        Assert.Null(started.PrintOffer);
        var done = await RunTask(taskId, TaskActions.Complete);
        Assert.Equal(PrintOffer.For(1006), done.PrintOffer);
        Assert.Null((await _server.Http.GetFromJsonAsync<StationTask>($"/api/v1/tasks/{taskId}", ApiJson.Options))!.PrintOffer);
    }

    // ---------------------------------------------------------------------------------------------------------------

    private static string[] Names(JsonElement element) => element.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();

    private async Task<JobSheet?> Sheet(int jobId) => await _server.Http.GetFromJsonAsync<JobSheet>($"/api/v1/jobs/{jobId}/sheet", ApiJson.Options);

    private async Task<JobDetail> Job(int jobId) => (await _server.Http.GetFromJsonAsync<JobDetail>($"/api/v1/jobs/{jobId}", ApiJson.Options))!;

    private Task<HttpResponseMessage> PostLaser(int jobId, string action, int version) =>
        _server.Http.PostAsJsonAsync($"/api/v1/jobs/{jobId}/laser/{action}", new LaserCommand(version, 1), ApiJson.Options);

    private async Task<JobDetail> RunLaser(int jobId, string action)
    {
        var response = await PostLaser(jobId, action, (await Job(jobId)).Version);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{action} {jobId}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<JobDetail>(ApiJson.Options))!;
    }

    private async Task<StationTask> RunTask(long taskId, string action)
    {
        var task = (await _server.Http.GetFromJsonAsync<StationTask>($"/api/v1/tasks/{taskId}", ApiJson.Options))!;
        var response = await _server.Http.PostAsJsonAsync($"/api/v1/tasks/{taskId}/{action}", new TaskCommand(task.Version, 1), ApiJson.Options);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{action} {taskId}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<StationTask>(ApiJson.Options))!;
    }
}
