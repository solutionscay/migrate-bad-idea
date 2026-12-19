using System.Net;
using System.Net.Http.Json;
using BadIdea.Contracts;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Tests;

/// <summary>
/// The rules of the Laser Queue (UI-07) that the first tests did not cover: the guards for a job without a laser, a
/// job that is not In Queue, a paused job and a task that is not In Work; "Task Complete"; product ids with spaces and
/// hyphens; a job without lines; a sheet without runs; a job that the laser completes (OP-JOB-06); the actions of each
/// laser status; and the header edits of the screen. Demo jobs 1018, 1019, 1021 and 1023 use Ventis 2; 1020 and 1022
/// use Ventis 1. Job 1017 is Entry and has no lines.
/// </summary>
public sealed class LaserQueueTests : IDisposable
{
    private const int JobA = 1018, JobB = 1019;
    private static readonly string[] LaserActionNames = [LaserActions.Start, LaserActions.Resume, LaserActions.Pause, LaserActions.Complete];

    private readonly TestHost _server = new();

    public void Dispose() => _server.Dispose();

    /// <summary>T-07-14: a job that is not In Queue, and a job without a laser, cannot start; the reason is a text for the person.</summary>
    [Fact]
    public async Task Start_is_refused_for_a_job_that_is_not_In_Queue_and_for_a_job_without_a_laser()
    {
        foreach (var status in new[] { JobStates.OnHold, JobStates.Pending })
        {
            await SetStatus(JobB, status);
            var job = await Job(JobB);
            Assert.DoesNotContain(LaserActions.Start, job.AllowedActions);
            var refused = await AssertRefused(await Post(JobB, LaserActions.Start, job.Version), ErrorCodes.InvalidJobState);
            Assert.Equal($"Job {JobB} cannot start: its status is \"{status}\", not \"In Queue\".", refused.Detail);
            Assert.Equal(TaskStates.Ready, refused.Current!.LaserStatus);
        }
        await SetStatus(JobB, JobStates.InQueue);
        Assert.Equal(TaskStates.InWork, (await Run(JobB, LaserActions.Start)).LaserStatus);

        // A job without a laser: the button shows (as for a busy laser), and the server gives the reason.
        await _server.WithDbAsync(async db =>
        {
            (await db.Jobs.SingleAsync(j => j.JobId == 1020)).LaserId = null;
            await db.SaveChangesAsync();
        });
        var noLaser = await Job(1020);
        Assert.DoesNotContain(LaserActions.Start, noLaser.AllowedActions);
        Assert.Equal((LaserActions.Start, ErrorCodes.LaserNotAssigned), (noLaser.Blocked?.Action, noLaser.Blocked?.Code));
        var problem = await AssertRefused(await Post(1020, LaserActions.Start, noLaser.Version), ErrorCodes.LaserNotAssigned);
        Assert.Equal("Job 1020 has no laser.", problem.Detail);
        Assert.Equal(0, _server.Scoped(db => db.LaserRuns.Count(r => r.JobId == 1020)));
    }

    /// <summary>T-05-10 (without the role part): Start is refused for a paused job, and Resume works.</summary>
    [Fact]
    public async Task A_paused_job_cannot_start_and_resumes()
    {
        await Run(JobA, LaserActions.Start);
        var paused = await Run(JobA, LaserActions.Pause);
        Assert.Equal([LaserActions.Resume], LaserOnly(paused));

        var problem = await AssertRefused(await Post(JobA, LaserActions.Start, paused.Version), ErrorCodes.InvalidTaskState);
        Assert.Equal("You cannot start this job: its laser status is \"Paused\", not \"Ready\".", problem.Detail);
        Assert.Single((await Job(JobA)).LaserRuns);

        var resumed = await Run(JobA, LaserActions.Resume);
        Assert.Equal((TaskStates.InWork, JobStates.InProgress, 2), (resumed.LaserStatus, resumed.JobStatusId, resumed.LaserRuns.Count));
        Assert.Null(resumed.LaserRuns[1].TimeStop);
    }

    /// <summary>T-07-16: pause and complete need the laser task In Work; a refusal changes nothing.</summary>
    [Fact]
    public async Task Pause_and_complete_are_refused_when_the_laser_task_is_not_In_Work()
    {
        var ready = await Job(JobA);
        foreach (var action in new[] { LaserActions.Pause, LaserActions.Complete })
        {
            var problem = await AssertRefused(await Post(JobA, action, ready.Version), ErrorCodes.InvalidTaskState);
            Assert.Equal($"You cannot {action} this job: its laser status is \"Ready\", not \"In Work\".", problem.Detail);
        }
        await Run(JobA, LaserActions.Start);
        var paused = await Run(JobA, LaserActions.Pause);
        foreach (var action in new[] { LaserActions.Pause, LaserActions.Complete })
            await AssertRefused(await Post(JobA, action, paused.Version), ErrorCodes.InvalidTaskState);

        var now = await Job(JobA);
        Assert.Equal((paused.Version, TaskStates.Paused), (now.Version, now.LaserStatus));
        Assert.NotNull(Assert.Single(now.LaserRuns).TimeStop);
        Assert.Equal(0, _server.Scoped(db => db.SubJobTasks.Count(t => t.JobId == JobA && t.TaskStatusId == TaskStates.Completed)));
    }

    /// <summary>T-07-12: "Task Complete" lists the jobs whose laser task is completed; the filters work with it.</summary>
    [Fact]
    public async Task Task_Complete_lists_the_jobs_whose_laser_task_is_completed()
    {
        // A paused laser task and a laser task in work are not complete.
        await Run(JobA, LaserActions.Start);
        await Run(JobA, LaserActions.Pause);
        await Run(1020, LaserActions.Start);
        var expected = _server.Scoped(db => db.SubJobTasks
            .Where(t => t.ProcessId == "Laser" && t.TaskStatusId == TaskStates.Completed)
            .Join(db.Jobs.Where(j => j.JobStatusId != JobStates.Canceled), t => t.JobId, j => j.JobId, (t, _) => t.JobId)
            .Distinct().OrderBy(id => id).ToList());
        Assert.NotEmpty(expected);
        var completed = await Queue("?show_completed=true");
        Assert.Equal(expected, completed.Select(r => r.JobId).Order());
        Assert.All(completed, row => Assert.Equal(TaskStates.Completed, row.LaserStatus));
        Assert.DoesNotContain(JobA, completed.Select(r => r.JobId));
        Assert.DoesNotContain(1020, completed.Select(r => r.JobId));

        await Run(JobA, LaserActions.Resume);
        await Run(JobA, LaserActions.Complete);
        Assert.Contains(JobA, (await Queue("?show_completed=true")).Select(r => r.JobId));
        Assert.DoesNotContain(JobA, (await Queue()).Select(r => r.JobId));

        // The filters work together with "Task Complete" (in FileMaker they did not).
        Assert.Equal([JobA], (await Queue($"?show_completed=true&q={JobA}")).Select(r => r.JobId));
        Assert.All(await Queue("?show_completed=true&product=brent2"), row => Assert.Equal("BRENT2", row.ProductId));
        Assert.All(await Queue("?show_completed=true&status=In%20Progress"), row => Assert.Equal(JobStates.InProgress, row.JobStatusId));
    }

    /// <summary>
    /// T-07-15, T-07-10 (laser part), OP-JOB-06 and T-07-27: a job of two parts whose ids have spaces and hyphens and
    /// whose route is only the laser. Its sheet has no runs: no average and no estimate. The commands apply to both
    /// lines; when the laser completes, the lines are complete and the job is Completed.
    /// </summary>
    [Fact]
    public async Task A_job_whose_lines_have_only_the_laser_task_becomes_Completed()
    {
        var jobId = await LaserOnlyJobAsync();
        var job = await Job(jobId);
        Assert.Equal(["LZ 10-A", "LZ-20 B"], job.Lines.Select(l => l.ProductId));
        Assert.Equal(["Laser", "Laser"], Tasks(jobId).Select(t => t.ProcessId));
        Assert.Contains(jobId, (await Queue()).Select(r => r.JobId));
        Assert.Contains(jobId, (await Queue("?product=lz 10-a")).Select(r => r.JobId));

        // T-07-27: a sheet without runs has no average and no estimate; the sheets needed are known.
        Assert.Equal((2, null, null, 0.0), (job.SheetsNeeded, job.LaserTimePerSheetSeconds, job.EstimatedSeconds, job.ActualLaserSeconds));

        var started = await Run(jobId, LaserActions.Start);
        Assert.All(Tasks(jobId), t => Assert.Equal(TaskStates.InWork, t.TaskStatusId));
        Assert.Null(started.LaserTimePerSheetSeconds); // an open run does not count (D-06)
        await Task.Delay(30);
        var paused = await Run(jobId, LaserActions.Pause);
        Assert.All(Tasks(jobId), t => Assert.Equal(TaskStates.Paused, t.TaskStatusId));
        var run = paused.LaserRuns.Single().ElapsedSeconds!.Value;
        Assert.Equal(run, paused.LaserTimePerSheetSeconds!.Value, 6); // the average of the one closed run of the file
        Assert.Equal(2 * run, paused.EstimatedSeconds!.Value, 6); // 2 sheets x the average

        await Run(jobId, LaserActions.Resume);
        var completed = await Run(jobId, LaserActions.Complete);
        Assert.Equal((TaskStates.Completed, JobStates.Completed), (completed.LaserStatus, completed.JobStatusId));
        // A completed job: no laser command, no status change, no cancel. Only the time editor (#10).
        Assert.Equal([TimeActions.EditTimes], completed.AllowedActions);
        Assert.All(Tasks(jobId), t => Assert.Equal(TaskStates.Completed, t.TaskStatusId));
        Assert.All(_server.Scoped(db => db.SubJobs.Where(s => s.JobId == jobId).ToList()), line => Assert.NotNull(line.CompletedAt));
        Assert.Equal(0, _server.Scoped(db => db.Lasers.Single(l => l.LaserId == "Ventis 1").JobInWork ?? 0)); // the laser is free
        Assert.DoesNotContain(jobId, (await Queue()).Select(r => r.JobId));
        Assert.Contains(jobId, (await Queue("?show_completed=true")).Select(r => r.JobId));
    }

    /// <summary>T-07-15: a job without lines has no laser status, no laser command and is not in the queue.</summary>
    [Fact]
    public async Task A_job_without_lines_has_no_laser_command()
    {
        var job = await Job(1017);
        Assert.Empty(job.Lines);
        Assert.Null(job.LaserStatus);
        Assert.Empty(LaserOnly(job));
        foreach (var action in LaserActionNames)
            await AssertRefused(await Post(1017, action, job.Version), ErrorCodes.InvalidTaskState);
        Assert.DoesNotContain(1017, (await Queue()).Select(r => r.JobId));
        Assert.DoesNotContain(1017, (await Queue("?show_completed=true")).Select(r => r.JobId));
        Assert.Equal(0, _server.Scoped(db => db.LaserRuns.Count(r => r.JobId == 1017)));
    }

    /// <summary>T-06-04 on the server: each laser status offers its own commands; the job offers the header edits.</summary>
    [Fact]
    public async Task Each_laser_status_offers_its_own_commands_and_the_header_edits()
    {
        string[] header = [JobActions.Update, JobActions.ChangeStatus, JobActions.Cancel];
        var ready = await Job(JobA);
        Assert.Equal([LaserActions.Start], LaserOnly(ready));
        Assert.All(header, action => Assert.Contains(action, ready.AllowedActions));

        var inWork = await Run(JobA, LaserActions.Start);
        Assert.Equal([LaserActions.Pause, LaserActions.Complete], LaserOnly(inWork));

        // The other job of the busy laser: no Start, but the reason (the button shows and the server explains).
        var other = await Job(JobB);
        Assert.Empty(LaserOnly(other));
        Assert.Equal((LaserActions.Start, ErrorCodes.LaserBusy), (other.Blocked?.Action, other.Blocked?.Code));
        Assert.Equal("Laser Ventis 2 already runs job 1018. Pause or complete that job first.", other.Blocked?.Detail);

        Assert.Equal([LaserActions.Resume], LaserOnly(await Run(JobA, LaserActions.Pause)));
        await Run(JobA, LaserActions.Resume);
        var completed = await Run(JobA, LaserActions.Complete);
        Assert.Empty(LaserOnly(completed));
        Assert.All(header, action => Assert.Contains(action, completed.AllowedActions)); // the job is still In Progress
        Assert.Null(completed.Blocked);
    }

    /// <summary>
    /// UI-07 header edits: Due Date, Priority and Shipping go with the version through OP-JOB-02, and the queue shows
    /// them. An old version is refused with the job as it is now. The status list of the screen has its own statuses.
    /// </summary>
    [Fact]
    public async Task The_header_edits_send_the_version_and_an_old_version_is_refused()
    {
        var choices = await _server.Http.GetFromJsonAsync<JobEntryChoices>("/api/v1/jobs/entry-choices", ApiJson.Options);
        var shipping = choices!.Shipping.First(s => s != "FedEx");
        var job = await Job(JobA);
        var due = new DateOnly(2027, 1, 15);

        var saved = await _server.Http.PatchAsJsonAsync($"/api/v1/jobs/{JobA}", Edit(job, 3, due, shipping), ApiJson.Options);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var now = await Job(JobA);
        Assert.Equal((3, due, shipping, job.Version + 1), (now.Priority, now.DueDate, now.ShippingId, now.Version));
        var row = (await Queue()).Single(r => r.JobId == JobA);
        Assert.Equal((3, due), (row.Priority, row.DueDate));
        // The other fields stay as they were.
        Assert.Equal((job.Customer, job.Description, job.ProductId, job.QuantityOrdered, job.CutSheetId, job.LaserId),
            (now.Customer, now.Description, now.ProductId, now.QuantityOrdered, now.CutSheetId, now.LaserId));

        var stale = await _server.Http.PatchAsJsonAsync($"/api/v1/jobs/{JobA}", Edit(job, 1, due, shipping), ApiJson.Options);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var problem = (await stale.Content.ReadFromJsonAsync<ApiProblem<JobEntryDetail>>(ApiJson.Options))!;
        Assert.Equal(ErrorCodes.StaleVersion, problem.Code);
        Assert.Equal((now.Version, 3), (problem.Current!.Version, problem.Current.Priority));
        Assert.Equal(3, (await Job(JobA)).Priority);

        Assert.Equal([JobStates.Canceled, JobStates.InQueue, JobStates.InProgress, JobStates.OnHold, JobStates.Pending],
            await _server.Http.GetFromJsonAsync<List<string>>($"/api/v1/lookups/job-status-transitions?screen={StatusScreens.Queue}", ApiJson.Options));
        var refused = await _server.Http.PostAsJsonAsync($"/api/v1/jobs/{JobA}/status",
            new StatusCommand(JobStates.Completed, StatusScreens.Queue, now.Version), ApiJson.Options);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
    }

    // ---------------------------------------------------------------------------------------------------------------

    private static JobFields Edit(JobDetail job, int priority, DateOnly due, string shipping) => new()
    {
        Version = job.Version, Customer = job.Customer, Description = job.Description, ShippingId = shipping, Priority = priority,
        DueDate = due, ProductId = job.ProductId, QuantityOrdered = job.QuantityOrdered, CutSheetId = job.CutSheetId, LaserId = job.LaserId,
    };

    private static List<string> LaserOnly(JobDetail job) => job.AllowedActions.Where(LaserActionNames.Contains).ToList();

    private List<SubJobTask> Tasks(int jobId) =>
        _server.Scoped(db => db.SubJobTasks.Where(t => t.JobId == jobId).OrderBy(t => t.ProductId).ToList());

    /// <summary>
    /// A new released job on Ventis 1: two parts with spaces and hyphens in their ids, two of each on the sheet, no
    /// process after the laser, and a new sheet with a program file and no runs. Quantity 4: 2 sheets.
    /// </summary>
    private async Task<int> LaserOnlyJobAsync()
    {
        await _server.WithDbAsync(async db =>
        {
            db.AddRange(new Product { ProductId = "LZ 10-A", Description = "Laser only part A" },
                new Product { ProductId = "LZ-20 B", Description = "Laser only part B" });
            await db.SaveChangesAsync();
        });
        var sheet = await Send<CutSheetDetail>(HttpMethod.Post, "cut-sheets", new NewCutSheet("LZ SHEET-1", "Laser only sheet", null, "Use the thin nozzle."));
        await Send<CutSheetDetail>(HttpMethod.Post, $"cut-sheets/{sheet.Id}/products", new NewCutSheetPart("LZ 10-A", 2));
        await Send<CutSheetDetail>(HttpMethod.Post, $"cut-sheets/{sheet.Id}/products", new NewCutSheetPart("LZ-20 B", 2));
        await Send<CutSheetDetail>(HttpMethod.Post, $"cut-sheets/{sheet.Id}/files", new NewProgramFile("Ventis 1", "LZ SHEET-1 V1.nc"));
        var job = await Send<JobEntryDetail>(HttpMethod.Post, "jobs", new JobFields
        {
            Customer = "Laser Test", Description = "Laser only", ProductId = "LZ 10-A", QuantityOrdered = 4,
            CutSheetId = "LZ SHEET-1", LaserId = "Ventis 1",
        });
        await Send<JobEntryDetail>(HttpMethod.Post, $"jobs/{job.JobId}/release", new ReleaseCommand(job.Version));
        Assert.Equal("Use the thin nozzle.", (await Job(job.JobId)).CutSheetNotes);
        return job.JobId;
    }

    private async Task<T> Send<T>(HttpMethod method, string path, object body)
    {
        var response = await _server.Http.SendAsync(new HttpRequestMessage(method, $"/api/v1/{path}") { Content = JsonContent.Create(body, options: ApiJson.Options) });
        Assert.True(response.IsSuccessStatusCode, $"{method} {path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(ApiJson.Options))!;
    }

    private async Task SetStatus(int jobId, string status)
    {
        var job = await Job(jobId);
        var response = await _server.Http.PostAsJsonAsync($"/api/v1/jobs/{jobId}/status",
            new StatusCommand(status, StatusScreens.Queue, job.Version), ApiJson.Options);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<JobDetail> Job(int jobId) =>
        (await _server.Http.GetFromJsonAsync<JobDetail>($"/api/v1/jobs/{jobId}", ApiJson.Options))!;

    private async Task<List<LaserQueueRow>> Queue(string query = "") =>
        (await _server.Http.GetFromJsonAsync<List<LaserQueueRow>>("/api/v1/laser-queue" + query, ApiJson.Options))!;

    private Task<HttpResponseMessage> Post(int jobId, string action, int version) =>
        _server.Http.PostAsJsonAsync($"/api/v1/jobs/{jobId}/laser/{action}", new LaserCommand(version, 1), ApiJson.Options);

    private async Task<JobDetail> Run(int jobId, string action)
    {
        var response = await Post(jobId, action, (await Job(jobId)).Version);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{action} {jobId}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<JobDetail>(ApiJson.Options))!;
    }

    private static async Task<ApiProblem<JobDetail>> AssertRefused(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ApiProblem<JobDetail>>(ApiJson.Options))!;
        Assert.Equal(code, problem.Code);
        return problem;
    }
}
