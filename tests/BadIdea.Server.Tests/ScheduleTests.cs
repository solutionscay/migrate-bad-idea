using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using BadIdea.Contracts;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BadIdea.Server.Tests;

/// <summary>
/// #11: scheduling (OP-SCHED-01 to OP-SCHED-03, BR-SCHED-01 to BR-SCHED-04). In the export, five Brake tasks have the
/// date 2024-04-17: 1006 KC0016, 1008 BRENT2 and 1008 KC0016 (Completed), 1015 KC0016 and 1015 BRENT2 (Ready). Jobs
/// 1006, 1008, 1010 and 1015 are on Ventis 2 on 2024-04-10, all past the laser. Demo job 1018 is at the laser.
/// </summary>
public sealed class ScheduleTests : IDisposable
{
    private static readonly DateOnly April17 = new(2024, 4, 17);
    private static readonly DateOnly April10 = new(2024, 4, 10);
    private readonly TestHost _server = new();

    public void Dispose() => _server.Dispose();

    /// <summary>
    /// T-07-29 (OP-SCHED-01): a laser with a program file for the sheet and a date are saved; a laser without a file is
    /// refused with 422; an old version gives 409 stale_version with the job as it is.
    /// </summary>
    [Fact]
    public async Task A_laser_needs_a_program_file_for_the_sheet()
    {
        var job = await Job(1018);
        Assert.Contains(ScheduleActions.SetLaser, job.AllowedActions);
        Assert.Contains(ScheduleActions.SetLaserDate, job.AllowedActions);
        var lasers = await Get<List<string>>($"lookups/lasers-for-cut-sheet?cut_sheet_id={job.CutSheetId}");
        Assert.NotEmpty(lasers);
        Assert.Equal(["Ventis 1", "Ventis 2"], await Get<List<string>>("lookups/lasers"));

        var saved = await Send<JobDetail>($"jobs/1018/laser-schedule", new LaserScheduleEdit(job.Version, lasers[^1], April17));
        Assert.Equal((lasers[^1], April17), (saved.LaserId, saved.LaserScheduleDate));
        Assert.True(saved.Version > job.Version);
        var day = await Get<ScheduleDay>($"schedule/laser?date=2024-04-17&laser_id={Uri.EscapeDataString(lasers[^1])}");
        Assert.Equal([1018], day.Items.Select(i => i.JobId));

        // A sheet with a file for Ventis 1 only: Ventis 2 is refused, and nothing changes.
        await _server.WithDbAsync(db => db.Jobs.Where(j => j.JobId == 1018)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.CutSheetId, "HR11GA-48X120-BRENT2").SetProperty(j => j.LaserId, "Ventis 1")));
        job = await Job(1018);
        var refused = await Patch("jobs/1018/laser-schedule", new LaserScheduleEdit(job.Version, "Ventis 2", April17));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        var problem = (await refused.Content.ReadFromJsonAsync<ApiProblem<JobDetail>>(ApiJson.Options))!;
        Assert.Equal(JobErrorCodes.LaserWithoutProgramFile, problem.Code);
        Assert.Equal("laser_id:no_program_file", string.Join(",", problem.Errors!.Select(e => $"{e.Field}:{e.Code}")));
        Assert.Equal("Ventis 1", (await Job(1018)).LaserId);
        // Only the date: the laser stays, and it is saved. No laser: saved too.
        Assert.Equal(April10, (await Send<JobDetail>("jobs/1018/laser-schedule", new LaserScheduleEdit(job.Version, "Ventis 1", April10))).LaserScheduleDate);
        Assert.Null((await Send<JobDetail>("jobs/1018/laser-schedule", new LaserScheduleEdit((await Job(1018)).Version, null, null))).LaserId);

        // An old version: 409 stale_version, with the job as it is now.
        var stale = await Patch("jobs/1018/laser-schedule", new LaserScheduleEdit(job.Version, "Ventis 1", April17));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var staleProblem = (await stale.Content.ReadFromJsonAsync<ApiProblem<JobDetail>>(ApiJson.Options))!;
        Assert.Equal((ErrorCodes.StaleVersion, (int?)null), (staleProblem.Code, staleProblem.Current!.LaserScheduleDate?.Day));
        Assert.Equal(HttpStatusCode.BadRequest, (await Patch("jobs/1018/laser-schedule", new LaserScheduleEdit(null, null, April17))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Patch("jobs/99999/laser-schedule", new LaserScheduleEdit(1, null, April17))).StatusCode);
    }

    /// <summary>
    /// T-07-29: after the laser step the laser and the date cannot change (409 invalid_task_state), and allowed_actions
    /// does not offer them. While the laser runs the job, only the date can change.
    /// </summary>
    [Fact]
    public async Task A_job_past_the_laser_cannot_get_a_new_laser_or_date()
    {
        var done = await Job(1006);
        Assert.Equal(TaskStates.Completed, done.LaserStatus);
        Assert.DoesNotContain(ScheduleActions.SetLaser, done.AllowedActions);
        Assert.DoesNotContain(ScheduleActions.SetLaserDate, done.AllowedActions);
        var refused = await Patch("jobs/1006/laser-schedule", new LaserScheduleEdit(done.Version, done.LaserId, April17));
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(ErrorCodes.InvalidTaskState, (await refused.Content.ReadFromJsonAsync<ApiProblem<JobDetail>>(ApiJson.Options))!.Code);
        // The same values again: nothing changes, so nothing is refused.
        Assert.Equal(done.LaserScheduleDate, (await Send<JobDetail>("jobs/1006/laser-schedule",
            new LaserScheduleEdit(done.Version, done.LaserId, done.LaserScheduleDate))).LaserScheduleDate);

        // In work: the date can change, the laser cannot.
        var job = await Job(1018);
        var started = await Send<JobDetail>("jobs/1018/laser/start", new LaserCommand(job.Version, 1), HttpMethod.Post);
        Assert.Equal(TaskStates.InWork, started.LaserStatus);
        Assert.Contains(ScheduleActions.SetLaserDate, started.AllowedActions);
        Assert.DoesNotContain(ScheduleActions.SetLaser, started.AllowedActions);
        var other = job.LaserId == "Ventis 1" ? "Ventis 2" : "Ventis 1";
        Assert.Equal(HttpStatusCode.Conflict, (await Patch("jobs/1018/laser-schedule", new LaserScheduleEdit(started.Version, other, April17))).StatusCode);
        Assert.Equal(April17, (await Send<JobDetail>("jobs/1018/laser-schedule",
            new LaserScheduleEdit(started.Version, started.LaserId, April17))).LaserScheduleDate);
    }

    /// <summary>
    /// T-07-29 (OP-SCHED-02): a task date is saved and the station queue shows it; a completed task is refused with 409;
    /// an old version gives 409 stale_version with the task as it is.
    /// </summary>
    [Fact]
    public async Task A_completed_task_cannot_get_a_new_date()
    {
        var open = await Task(TaskId(1015, "BRENT2", "Brake"));
        Assert.Contains(ScheduleActions.SetTaskDate, open.AllowedActions);
        var saved = await Send<StationTask>($"tasks/{open.TaskId}/schedule", new TaskScheduleEdit(open.Version, new DateOnly(2024, 4, 18)));
        Assert.Equal(new DateOnly(2024, 4, 18), saved.ScheduleDate);
        Assert.Contains(await Get<List<StationQueueRow>>("stations/brake/queue"), r => r.TaskId == open.TaskId && r.ScheduleDate == new DateOnly(2024, 4, 18));
        Assert.Null((await Send<StationTask>($"tasks/{open.TaskId}/schedule", new TaskScheduleEdit(saved.Version, null))).ScheduleDate);

        var stale = await Patch($"tasks/{open.TaskId}/schedule", new TaskScheduleEdit(open.Version, April17));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var problem = (await stale.Content.ReadFromJsonAsync<ApiProblem<StationTask>>(ApiJson.Options))!;
        Assert.Equal((ErrorCodes.StaleVersion, open.TaskId), (problem.Code, problem.Current!.TaskId));

        var done = await Task(TaskId(1008, "BRENT2", "Brake"));
        Assert.Equal(TaskStates.Completed, done.TaskStatus);
        Assert.DoesNotContain(ScheduleActions.SetTaskDate, done.AllowedActions);
        var refused = await Patch($"tasks/{done.TaskId}/schedule", new TaskScheduleEdit(done.Version, new DateOnly(2024, 4, 18)));
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(ErrorCodes.InvalidTaskState, (await refused.Content.ReadFromJsonAsync<ApiProblem<StationTask>>(ApiJson.Options))!.Code);
        Assert.Equal(April17, (await Task(done.TaskId)).ScheduleDate);

        // The laser task is not a station task: no date here.
        var laser = await Task(TaskId(1018, "BRENT", "Laser"));
        Assert.DoesNotContain(ScheduleActions.SetTaskDate, laser.AllowedActions);
        Assert.Equal(HttpStatusCode.Conflict, (await Patch($"tasks/{laser.TaskId}/schedule", new TaskScheduleEdit(laser.Version, April17))).StatusCode);
    }

    /// <summary>
    /// BR-SCHED-02, BR-SCHED-03, OD-06-09: the Brake day of April 17 has the five tasks of the export, completed ones
    /// included; the total is the sum of their estimates, and the tasks of other stations on that day do not count.
    /// </summary>
    [Fact]
    public async Task The_station_day_lists_its_own_tasks_and_their_total()
    {
        var day = await Get<ScheduleDay>("schedule/stations/brake?date=2024-04-17");
        Assert.Equal(["1006 KC0016", "1008 BRENT2", "1008 KC0016", "1015 BRENT2", "1015 KC0016"], day.Items.Select(i => $"{i.JobId} {i.ProductId}"));
        Assert.Equal((Stations.Brake, April17), (day.Resource, day.Date));
        Assert.Equal(day.Items.Sum(i => i.EstimatedSeconds ?? 0), day.TotalSeconds);
        Assert.Equal(198.0, day.Items.Single(i => i.JobId == 1015 && i.ProductId == "BRENT2").EstimatedSeconds); // 33 s x 6
        Assert.Contains(day.Items, i => i.Status == TaskStates.Completed);

        // Finishing on the same date has its own two tasks; no Brake task there.
        var finishing = await Get<ScheduleDay>("schedule/stations/finishing?date=2024-04-17");
        Assert.Equal(2, finishing.Items.Count);
        Assert.DoesNotContain(finishing.Items, i => day.Items.Any(b => b.TaskId == i.TaskId));

        var empty = await Get<ScheduleDay>("schedule/stations/weld?date=2030-01-01");
        Assert.Equal((0, 0.0, false), (empty.Items.Count, empty.TotalSeconds, empty.Full));
        Assert.Equal(HttpStatusCode.NotFound, (await _server.Http.GetAsync("/api/v1/schedule/stations/laser?date=2024-04-17")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _server.Http.GetAsync("/api/v1/schedule/stations/brake")).StatusCode);
    }

    /// <summary>
    /// BR-SCHED-01, OD-06-08: the laser day lists the jobs with that laser and that date, completed ones included, and
    /// the total is the sum of their laser estimates (sheets x average).
    /// </summary>
    [Fact]
    public async Task The_laser_day_lists_the_jobs_of_the_laser_and_date_and_their_total()
    {
        var day = await Get<ScheduleDay>("schedule/laser?date=2024-04-10&laser_id=Ventis%202");
        Assert.Equal([1006, 1008, 1010, 1015], day.Items.Select(i => i.JobId));
        Assert.All(day.Items, i => Assert.Equal(TaskStates.Completed, i.Status));
        foreach (var item in day.Items) Assert.Equal((await Job(item.JobId)).EstimatedSeconds, item.EstimatedSeconds);
        Assert.Equal(day.Items.Sum(i => i.EstimatedSeconds ?? 0), day.TotalSeconds);
        Assert.Equal(ScheduleRules.IsFull(day.TotalSeconds), day.Full);

        // The other laser on the same date: job 1007 only.
        Assert.Equal([1007], (await Get<ScheduleDay>("schedule/laser?date=2024-04-10&laser_id=Ventis%201")).Items.Select(i => i.JobId));
        Assert.Equal(HttpStatusCode.BadRequest, (await _server.Http.GetAsync("/api/v1/schedule/laser?date=2024-04-10")).StatusCode);
    }

    /// <summary>T-07-30 (D-42): 7:59 is not a full day; 8:00 is, exactly. The station total and the laser total use it.</summary>
    [Fact]
    public async Task A_total_of_8_hours_is_a_full_day_and_7_59_is_not()
    {
        Assert.False(ScheduleRules.IsFull(7 * 3600 + 59 * 60));
        Assert.True(ScheduleRules.IsFull(8 * 3600));
        Assert.False(ScheduleRules.IsFull(8 * 3600 - 1));

        // One Brake task on an empty day, with an average that makes the estimate 7:59, then 8:00 (BRENT2: 6 parts).
        var task = await Task(TaskId(1015, "BRENT2", "Brake"));
        await Send<StationTask>($"tasks/{task.TaskId}/schedule", new TaskScheduleEdit(task.Version, new DateOnly(2030, 1, 7)));
        async Task<ScheduleDay> DayWithAverage(int seconds)
        {
            await _server.WithDbAsync(async db =>
            {
                await db.TaskTimes.Where(t => t.ProductId == "BRENT2" && t.ProcessId == "Brake").ExecuteDeleteAsync();
                var start = new DateTime(2024, 1, 1, 8, 0, 0, DateTimeKind.Utc);
                db.TaskTimes.Add(new Data.TaskTime
                {
                    JobId = 1006, ProductId = "BRENT2", ProcessId = "Brake", TimeStart = start, TimeStop = start.AddSeconds(seconds), Quantity = 6,
                });
                await db.SaveChangesAsync();
            });
            return await Get<ScheduleDay>("schedule/stations/brake?date=2030-01-07");
        }
        var under = await DayWithAverage(7 * 3600 + 59 * 60); // 6 parts in 7:59: average 4790 s, x 6 = 7:59
        Assert.Equal((7 * 3600 + 59 * 60.0, false), (under.TotalSeconds, under.Full));
        var full = await DayWithAverage(8 * 3600);
        Assert.Equal((8 * 3600.0, true), (full.TotalSeconds, full.Full));
    }

    /// <summary>Each edit sends the schedule event and the event of the queue that shows the value, after the commit.</summary>
    [Fact]
    public async Task An_edit_tells_the_schedule_and_the_queue()
    {
        var events = new ConcurrentQueue<QueueChanged>();
        await using var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(_server.Http.BaseAddress!, ApiRoutes.Hub), options =>
            {
                options.HttpMessageHandlerFactory = _ => _server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
            })
            .AddJsonProtocol(options => ApiJson.Configure(options.PayloadSerializerOptions))
            .Build();
        hub.On<QueueChanged>(ApiRoutes.QueueChanged, events.Enqueue);
        await hub.StartAsync();

        var task = await Task(TaskId(1015, "BRENT2", "Brake"));
        await Send<StationTask>($"tasks/{task.TaskId}/schedule", new TaskScheduleEdit(task.Version, new DateOnly(2024, 4, 18)));
        var job = await Job(1018);
        await Send<JobDetail>("jobs/1018/laser-schedule", new LaserScheduleEdit(job.Version, job.LaserId, April17));

        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (events.Count < 5 && DateTime.UtcNow < deadline) await System.Threading.Tasks.Task.Delay(50);
        Assert.Contains(new QueueChanged(ChangeScopes.Schedule, 1015, task.TaskId), events);
        Assert.Contains(new QueueChanged(ChangeScopes.Queue(Stations.Brake), 1015, task.TaskId), events);
        Assert.Contains(new QueueChanged(ChangeScopes.Schedule, 1018), events);
        Assert.Contains(new QueueChanged(ChangeScopes.Laser, 1018), events);
        Assert.Contains(new QueueChanged(ChangeScopes.Jobs, 1018), events);
    }

    private long TaskId(int jobId, string productId, string processId) =>
        _server.Scoped(db => db.SubJobTasks.Single(t => t.JobId == jobId && t.ProductId == productId && t.ProcessId == processId).Id);

    private async Task<T> Get<T>(string path) => (await _server.Http.GetFromJsonAsync<T>($"/api/v1/{path}", ApiJson.Options))!;
    private Task<StationTask> Task(long taskId) => Get<StationTask>($"tasks/{taskId}");
    private Task<JobDetail> Job(int jobId) => Get<JobDetail>($"jobs/{jobId}");

    private Task<HttpResponseMessage> Patch(string path, object edit) =>
        _server.Http.PatchAsJsonAsync($"/api/v1/{path}", edit, ApiJson.Options);

    private async Task<T> Send<T>(string path, object body, HttpMethod? method = null)
    {
        var response = await _server.Http.SendAsync(new HttpRequestMessage(method ?? HttpMethod.Patch, $"/api/v1/{path}")
        {
            Content = JsonContent.Create(body, options: ApiJson.Options),
        });
        Assert.True(response.IsSuccessStatusCode, $"{path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(ApiJson.Options))!;
    }
}
