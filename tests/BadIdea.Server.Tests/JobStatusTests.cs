using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Tests;

/// <summary>
/// The Master Job Queue on the server (OP-JOB-07 view master, BR-JOB-13) and the job status commands of all screens:
/// change the status by hand (OP-JOB-04, BR-JOB-10) and cancel (OP-JOB-05, BR-JOB-11). Each test has its own server
/// and database, loaded from the export. The demo jobs 1018 to 1023 are In Queue with their laser task Ready.
/// </summary>
public sealed class JobStatusTests : IDisposable
{
    private const long Operator1 = 1;
    private readonly TestHost _server = new();

    public void Dispose() => _server.Dispose();

    /// <summary>T-06-08, T-07-08 and T-05-08: each screen has its own list; a status of another screen and "Completed" are refused.</summary>
    [Fact]
    public async Task Each_screen_permits_its_own_statuses_and_refuses_the_others()
    {
        Assert.Equal(["Canceled", "In Queue", "Entry", "On Hold", "Pending"], await Choices(StatusScreens.Entry));
        Assert.Equal(["Canceled", "In Queue", "Entry", "On Hold", "Pending"], await Choices(StatusScreens.Master));
        Assert.Equal(["Canceled", "In Queue", "In Progress", "On Hold", "Pending"], await Choices(StatusScreens.Queue));
        await AssertRefused(await _server.Http.GetAsync("/api/v1/lookups/job-status-transitions?screen=office"),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed);

        // Permitted changes: each one adds 1 to the version.
        var job = await Master(1018);
        job = await Change(job, JobStates.OnHold, StatusScreens.Master);
        Assert.Equal((JobStates.OnHold, 2), (job.JobStatusId, job.Version));
        job = await Change(job, JobStates.Pending, StatusScreens.Entry);
        job = await Change(job, JobStates.InProgress, StatusScreens.Queue);
        job = await Change(job, JobStates.InQueue, StatusScreens.Master);
        Assert.Equal((JobStates.InQueue, 5), (job.JobStatusId, job.Version));
        Assert.Equal(JobStates.InQueue, Status(1018));

        // Refused changes write nothing.
        var other = await AssertRefused(await PostStatus(job, JobStates.InProgress, StatusScreens.Master),
            HttpStatusCode.UnprocessableEntity, JobStatusErrorCodes.TransitionNotAllowed);
        Assert.Contains("Canceled, In Queue, Entry, On Hold, Pending", other.Detail);
        Assert.Equal(job.Version, other.Current!.Version); // the job as it is now
        foreach (var screen in StatusScreens.All)
        {
            var completed = await AssertRefused(await PostStatus(job, JobStates.Completed, screen),
                HttpStatusCode.UnprocessableEntity, JobStatusErrorCodes.TransitionNotAllowed);
            Assert.StartsWith("No person can set the status \"Completed\".", completed.Detail);
        }
        await AssertRefused(await PostStatus(job, "Shipped", StatusScreens.Master), HttpStatusCode.UnprocessableEntity, JobStatusErrorCodes.TransitionNotAllowed);
        await AssertRefused(await PostStatus(job, JobStates.OnHold, "office"), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed);
        await AssertRefused(await PostStatus(job, "", StatusScreens.Master), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed);
        // A released job cannot go back to Entry: the release happens one time only.
        var entry = await AssertRefused(await PostStatus(job, JobStates.Entry, StatusScreens.Entry), HttpStatusCode.Conflict, ErrorCodes.InvalidJobState);
        Assert.Contains("cannot go back to \"Entry\"", entry.Detail);
        // An old version: 409 stale_version with the job as it is now.
        var stale = await AssertRefused(await PostStatus(job with { Version = 1 }, JobStates.OnHold, StatusScreens.Master),
            HttpStatusCode.Conflict, ErrorCodes.StaleVersion);
        Assert.Equal((JobStates.InQueue, job.Version), (stale.Current!.JobStatusId, stale.Current.Version));
        Assert.Equal((JobStates.InQueue, job.Version), ((await Master(1018)).JobStatusId, (await Master(1018)).Version));

        // An unreleased job can go to Entry and back.
        var unreleased = await Change(await Master(1017), JobStates.OnHold, StatusScreens.Entry);
        Assert.Equal(JobStates.Entry, (await Change(unreleased, JobStates.Entry, StatusScreens.Entry)).JobStatusId);
    }

    /// <summary>
    /// T-07-09 and BR-JOB-11: cancel stops the time that runs, makes the laser free, pauses the running task and
    /// deletes no rows. The job keeps the reason and leaves the queues; it cannot resume, and it stays canceled.
    /// </summary>
    [Fact]
    public async Task Cancel_stops_the_time_frees_the_laser_pauses_the_running_task_and_deletes_no_rows()
    {
        var started = await Laser(1018, LaserActions.Start, (await Master(1018)).Version);
        Assert.Equal(1018, LaserOf(1018).JobInWork);
        await _server.WithDbAsync(db =>
        {
            // A station time that runs on a task of the job (the stations come later; the row is enough for the rule).
            db.Add(new TaskTime { JobId = 1018, ProductId = "BRENT", ProcessId = "Brake", TimeStart = DateTime.UtcNow.AddMinutes(-5) });
            return db.SaveChangesAsync();
        });
        var before = Rows(1018);
        var statusesBefore = TaskStatuses(1018);
        Assert.Contains(("BRENT", Process.Laser, TaskStates.InWork), statusesBefore);

        // The reason is required.
        var job = await Master(1018);
        var noReason = await AssertRefused(await PostCancel(job, "  "), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed);
        Assert.Equal("reason", Assert.Single(noReason.Errors!).Field);
        Assert.Equal((JobStates.InProgress, 1018), (Status(1018), LaserOf(1018).JobInWork));

        var canceled = await Cancel(job, "The customer canceled the order.");
        Assert.Equal((JobStates.Canceled, "The customer canceled the order.", job.Version + 1),
            (canceled.JobStatusId, canceled.CancelReason, canceled.Version));
        Assert.Equal([JobActions.Update], canceled.AllowedActions); // no status change, no second cancel

        // Nothing is deleted. The running task is Paused; the other tasks keep their status.
        Assert.Equal(before, Rows(1018));
        Assert.Equal(statusesBefore.Select(t => t.Process == Process.Laser ? t with { Status = TaskStates.Paused } : t), TaskStatuses(1018));
        Assert.Null(LaserOf(1018).JobInWork);
        Assert.Equal(0, _server.Scoped(db => db.LaserRuns.Count(r => r.JobId == 1018 && r.TimeStop == null)));
        Assert.Equal(0, _server.Scoped(db => db.TaskTimes.Count(t => t.JobId == 1018 && t.TimeStop == null)));
        Assert.Equal(1, _server.Scoped(db => db.LaserRuns.Count(r => r.JobId == 1018 && r.TimeStop != null)));

        // The job leaves the queues and the default list; "any status" still shows it.
        Assert.DoesNotContain(1018, (await LaserQueue()).Select(r => r.JobId));
        Assert.DoesNotContain(1018, (await MasterList("")).Select(r => r.JobId));
        Assert.Contains(1018, (await MasterList("&any_status=true")).Select(r => r.JobId));

        // Resume is refused for a canceled job, and the laser view does not offer it.
        var laserJob = (await _server.Http.GetFromJsonAsync<JobDetail>("/api/v1/jobs/1018", ApiJson.Options))!;
        Assert.Equal(TaskStates.Paused, laserJob.LaserStatus);
        Assert.DoesNotContain(LaserActions.Resume, laserJob.AllowedActions);
        var resume = await AssertRefused(await PostLaser(1018, LaserActions.Resume, canceled.Version), HttpStatusCode.Conflict, ErrorCodes.InvalidJobState);
        Assert.Equal("Job 1018 is canceled. A canceled job cannot resume.", resume.Detail);

        // A canceled job stays canceled.
        await AssertRefused(await PostCancel(canceled, "Again."), HttpStatusCode.Conflict, ErrorCodes.InvalidJobState);
        await AssertRefused(await PostStatus(canceled, JobStates.InQueue, StatusScreens.Master), HttpStatusCode.Conflict, ErrorCodes.InvalidJobState);
        Assert.Equal(started.LaserRuns.Count, (await _server.Http.GetFromJsonAsync<JobDetail>("/api/v1/jobs/1018", ApiJson.Options))!.LaserRuns.Count);
    }

    /// <summary>T-07-09: a completed job cannot be canceled, and its status cannot change.</summary>
    [Fact]
    public async Task A_completed_job_cannot_be_canceled_or_changed()
    {
        await _server.WithDbAsync(async db =>
        {
            (await db.Jobs.SingleAsync(j => j.JobId == 1019)).JobStatusId = JobStates.Completed;
            await db.SaveChangesAsync();
        });
        var job = await Master(1019);
        Assert.Equal([JobActions.Update], job.AllowedActions);
        var cancel = await AssertRefused(await PostCancel(job, "Too late."), HttpStatusCode.Conflict, ErrorCodes.InvalidJobState);
        Assert.Equal("Job 1019 is completed. Its status cannot change, and it cannot be canceled.", cancel.Detail);
        await AssertRefused(await PostStatus(job, JobStates.OnHold, StatusScreens.Master), HttpStatusCode.Conflict, ErrorCodes.InvalidJobState);
        Assert.Equal((JobStates.Completed, job.Version), (Status(1019), (await Master(1019)).Version));
    }

    /// <summary>"Canceled" in a status list does the same as the Cancel button: it needs the reason too.</summary>
    [Fact]
    public async Task Canceled_in_a_status_list_does_the_same_as_the_cancel_button()
    {
        await Laser(1020, LaserActions.Start, (await Master(1020)).Version);
        var job = await Master(1020);
        await AssertRefused(await PostStatus(job, JobStates.Canceled, StatusScreens.Queue), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed);
        Assert.Equal(1020, LaserOf(1020).JobInWork);

        var canceled = await Change(job, JobStates.Canceled, StatusScreens.Queue, "Wrong material.");
        Assert.Equal((JobStates.Canceled, "Wrong material."), (canceled.JobStatusId, canceled.CancelReason));
        Assert.Null(LaserOf(1020).JobInWork);
        Assert.Equal(0, _server.Scoped(db => db.LaserRuns.Count(r => r.JobId == 1020 && r.TimeStop == null)));
        Assert.Contains((Process.Laser, TaskStates.Paused), TaskStatuses(1020).Select(t => (t.Process, t.Status)));
        Assert.DoesNotContain(1020, (await LaserQueue()).Select(r => r.JobId));
    }

    /// <summary>T-07-11, Master Job Queue part (BR-JOB-13): In Queue, Pending and In Progress by default, and the filters.</summary>
    [Fact]
    public async Task The_master_list_shows_In_Queue_Pending_and_In_Progress_by_default_and_filters()
    {
        var all = await MasterList("&any_status=true");
        Assert.Equal(17, all.Count);
        var standard = await MasterList("");
        Assert.Equal(all.Where(r => r.JobStatusId is JobStates.InQueue or JobStates.InProgress).Select(r => r.JobId), standard.Select(r => r.JobId));
        Assert.DoesNotContain(1017, standard.Select(r => r.JobId)); // Entry

        await Change(await Master(1019), JobStates.OnHold, StatusScreens.Master);
        await Change(await Master(1020), JobStates.Pending, StatusScreens.Master);
        var now = (await MasterList("")).Select(r => r.JobId).ToList();
        Assert.DoesNotContain(1019, now);
        Assert.Contains(1020, now); // Pending has the sequence 2
        Assert.Equal([1019], (await MasterList("&status=On%20Hold")).Select(r => r.JobId));
        Assert.Equal([1020, 1021, 1022, 1023], (await MasterList("&q=102")).Select(r => r.JobId));
        var kc0012 = await MasterList("&product=kc0012");
        Assert.Contains(1006, kc0012.Select(r => r.JobId)); // a line of job 1006 is KC0012
        Assert.All(kc0012, r => Assert.True(_server.Scoped(db => db.SubJobs.Any(s => s.JobId == r.JobId && s.ProductId == "KC0012"))
            || r.ProductId == "KC0012"));
        Assert.Empty(await MasterList("&q=9999"));
        var row = Assert.Single(await MasterList("&q=1006"));
        Assert.Equal(("Weld", TaskStates.Ready), (row.MinTask, row.TaskStatus));
        await AssertRefused(await _server.Http.GetAsync("/api/v1/jobs?view=office"), HttpStatusCode.BadRequest, ErrorCodes.BadRequest);
    }

    /// <summary>UI-01: the lines with their images, and the tasks without the "Completed" pseudo-task (BR-STATION-08).</summary>
    [Fact]
    public async Task The_master_detail_has_the_lines_with_their_images_and_the_tasks_without_the_Completed_pseudo_task()
    {
        var job = await Master(1006);
        Assert.Equal(["BRENT", "BRENT2", "KC0012", "KC0016"], job.Lines.Select(l => l.ProductId));
        Assert.Equal((4, 0), (job.Lines[0].PartQuantity, job.Lines[0].PartsShipped));
        Assert.All(job.Lines, l => Assert.Equal(_server.Scoped(db => db.Products.Single(p => p.ProductId == l.ProductId).ImageFileId ?? 0), l.ProductImageFileId ?? 0));
        Assert.Contains(job.Lines, l => l.ProductImageFileId is not null);

        Assert.DoesNotContain(job.Tasks, t => t.ProcessId == Process.CompletedMarker);
        Assert.Equal(_server.Scoped(db => db.SubJobTasks.Count(t => t.JobId == 1006 && t.ProcessId != Process.CompletedMarker)), job.Tasks.Count);
        Assert.False(_server.Scoped(db => db.SubJobTasks.Any(t => t.ProcessId == Process.CompletedMarker))); // #9: the load removes them
        Assert.Equal(["Laser", "Brake", "Weld", "Blast", "Finishing"], job.Tasks.Where(t => t.ProductId == "BRENT").Select(t => t.ProcessId));
        Assert.Equal(job.Tasks.OrderBy(t => t.ProductId, StringComparer.Ordinal).Select(t => t.ProductId), job.Tasks.Select(t => t.ProductId));
        Assert.Equal([JobActions.Update, JobActions.ChangeStatus, JobActions.Cancel], job.AllowedActions);

        var unreleased = await Master(1017);
        Assert.Empty(unreleased.Lines);
        Assert.Empty(unreleased.Tasks);
        await AssertRefused(await _server.Http.GetAsync("/api/v1/jobs/9999/master"), HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    /// <summary>Each refusal code of the status commands is problem+json with a text for the user.</summary>
    [Fact]
    public async Task Each_status_refusal_code_is_problem_json_with_a_text_for_the_user()
    {
        var job = await Master(1021);
        var codes = new[]
        {
            (await AssertRefused(await PostStatus(job, JobStates.InProgress, StatusScreens.Entry), HttpStatusCode.UnprocessableEntity,
                JobStatusErrorCodes.TransitionNotAllowed)).Code,
        };
        var all = typeof(JobStatusErrorCodes).GetFields().Select(f => (string)f.GetValue(null)!);
        Assert.Equal(all.Order(), codes.Order());
        await AssertRefused(await _server.Http.PostAsJsonAsync("/api/v1/jobs/9999/cancel", new CancelCommand("x", 1), ApiJson.Options),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    // -----------------------------------------------------------------------------------------------------------

    private async Task<List<string>> Choices(string screen) =>
        (await _server.Http.GetFromJsonAsync<List<string>>($"/api/v1/lookups/job-status-transitions?screen={screen}", ApiJson.Options))!;

    private async Task<MasterJobDetail> Master(int jobId) =>
        (await _server.Http.GetFromJsonAsync<MasterJobDetail>($"/api/v1/jobs/{jobId}/master", ApiJson.Options))!;

    private async Task<List<JobListRow>> MasterList(string query) =>
        (await _server.Http.GetFromJsonAsync<List<JobListRow>>("/api/v1/jobs?view=master" + query, ApiJson.Options))!;

    private async Task<List<LaserQueueRow>> LaserQueue() =>
        (await _server.Http.GetFromJsonAsync<List<LaserQueueRow>>("/api/v1/laser-queue", ApiJson.Options))!;

    private Task<HttpResponseMessage> PostStatus(MasterJobDetail job, string status, string screen, string? reason = null) =>
        _server.Http.PostAsJsonAsync($"/api/v1/jobs/{job.JobId}/status", new StatusCommand(status, screen, job.Version, reason), ApiJson.Options);

    private async Task<MasterJobDetail> Change(MasterJobDetail job, string status, string screen, string? reason = null)
    {
        var response = await PostStatus(job, status, screen, reason);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<MasterJobDetail>(ApiJson.Options))!;
    }

    private Task<HttpResponseMessage> PostCancel(MasterJobDetail job, string reason) =>
        _server.Http.PostAsJsonAsync($"/api/v1/jobs/{job.JobId}/cancel", new CancelCommand(reason, job.Version), ApiJson.Options);

    private async Task<MasterJobDetail> Cancel(MasterJobDetail job, string reason)
    {
        var response = await PostCancel(job, reason);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<MasterJobDetail>(ApiJson.Options))!;
    }

    private Task<HttpResponseMessage> PostLaser(int jobId, string action, int version) =>
        _server.Http.PostAsJsonAsync($"/api/v1/jobs/{jobId}/laser/{action}", new LaserCommand(version, Operator1), ApiJson.Options);

    private async Task<JobDetail> Laser(int jobId, string action, int version)
    {
        var response = await PostLaser(jobId, action, version);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JobDetail>(ApiJson.Options))!;
    }

    private string Status(int jobId) => _server.Scoped(db => db.Jobs.Single(j => j.JobId == jobId).JobStatusId ?? "");

    private Data.Laser LaserOf(int jobId) => _server.Scoped(db =>
    {
        var laserId = db.Jobs.Single(j => j.JobId == jobId).LaserId;
        return db.Lasers.AsNoTracking().Single(l => l.LaserId == laserId);
    });

    private (int Lines, int Tasks, int Runs, int Times) Rows(int jobId) => _server.Scoped(db => (
        db.SubJobs.Count(s => s.JobId == jobId), db.SubJobTasks.Count(t => t.JobId == jobId),
        db.LaserRuns.Count(r => r.JobId == jobId), db.TaskTimes.Count(t => t.JobId == jobId)));

    private List<(string Product, string Process, string Status)> TaskStatuses(int jobId) => _server.Scoped(db =>
        db.SubJobTasks.Where(t => t.JobId == jobId).OrderBy(t => t.ProductId).ThenBy(t => t.ProcessSequence)
            .Select(t => new { t.ProductId, t.ProcessId, t.TaskStatusId }).AsEnumerable()
            .Select(t => (t.ProductId, t.ProcessId, t.TaskStatusId)).ToList());

    private static async Task<ApiProblem<MasterJobDetail>> AssertRefused(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, $"{response.StatusCode}: {body}");
        Assert.Equal(ProblemMiddleware.ContentType, response.Content.Headers.ContentType?.MediaType);
        var problem = JsonSerializer.Deserialize<ApiProblem<MasterJobDetail>>(body, ApiJson.Options)!;
        Assert.Equal(code, problem.Code);
        Assert.EndsWith(".", problem.Detail);
        foreach (var word in new[] { "SQLite", "constraint", "Exception", "System.", "UNIQUE", "FOREIGN" })
            Assert.DoesNotContain(word, problem.Detail);
        return problem;
    }
}
