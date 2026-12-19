using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using BadIdea.Contracts;
using BadIdea.Server.Data;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Tests;

/// <summary>
/// The station queues (OP-STATION-01 to OP-STATION-04, UI-08). In the export, job 1014 has these lines: BRENT at
/// Finishing (Ready), BRENT2 at Brake (Ready; then Weld, Blast, Tap, Finishing), KC0012 complete, and KC0016 at Brake
/// (Ready; its last task). All loaded jobs are In Progress.
/// </summary>
public sealed class StationQueueTests : IDisposable
{
    private readonly TestHost _server = new();

    public void Dispose() => _server.Dispose();

    /// <summary>T-05-17: each queue has the lines whose open task is at its station (BR-STATION-01). The demo jobs are still at the laser.</summary>
    [Fact]
    public async Task Each_queue_has_the_lines_of_the_demo_data_whose_open_task_is_at_its_station()
    {
        var expected = new Dictionary<string, string[]>
        {
            ["brake"] = ["1014 BRENT2", "1014 KC0016", "1015 BRENT2", "1015 KC0016"],
            ["weld"] = ["1006 BRENT2", "1007 BRENT", "1007 BRENT2", "1009 KC0015", "1009 KC0017", "1011 BRENT2", "1013 BRENT2", "1015 KC0015", "1015 KC0017"],
            ["blast"] = [],
            ["tap"] = [],
            ["finishing"] = ["1006 BRENT", "1010 BRENT", "1014 BRENT"],
        };
        foreach (var (station, lines) in expected)
        {
            var rows = await Queue(station);
            Assert.Equal(lines, rows.Select(r => $"{r.JobId} {r.ProductId}").Order(StringComparer.Ordinal));
            Assert.All(rows, r => Assert.Equal((Stations.FromKey(station), TaskStates.Ready, JobStates.InProgress), (r.Task, r.TaskStatus, r.JobStatusId)));
            // The order: priority, due date, job, part.
            Assert.Equal(rows.OrderBy(r => r.Priority).ThenBy(r => r.DueDate).ThenBy(r => r.JobId).ThenBy(r => r.ProductId, StringComparer.Ordinal), rows);
        }
        // Priority first, then the due date: job 1015 (due later) with priority 1 comes before job 1014 with priority 3.
        await _server.WithDbAsync(async db =>
        {
            (await db.Jobs.SingleAsync(j => j.JobId == 1014)).Priority = 3;
            (await db.Jobs.SingleAsync(j => j.JobId == 1015)).Priority = 1;
            await db.SaveChangesAsync();
        });
        Assert.Equal([1015, 1015, 1014, 1014], (await Queue("brake")).Select(r => r.JobId));

        var weld = (await Queue("weld")).First(r => r is { JobId: 1007, ProductId: "BRENT" });
        Assert.Equal(("Test Part for Brent", 1, new DateOnly(2024, 4, 16)), (weld.Description, weld.Priority, weld.ScheduleDate));

        // Task Complete: the completed tasks of this station only.
        var done = await Queue("brake", "?show_completed=true");
        Assert.Equal(_server.Scoped(db => db.SubJobTasks.Count(t => t.ProcessId == "Brake" && t.TaskStatusId == TaskStates.Completed)), done.Count);
        Assert.All(done, r => Assert.Equal(("Brake", TaskStates.Completed), (r.Task, r.TaskStatus)));
        Assert.Contains(done, r => r is { JobId: 1006, ProductId: "BRENT" });

        var unknown = await _server.Http.GetAsync("/api/v1/stations/paint/queue");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    /// <summary>
    /// T-07-20, BR-STATION-03: the filters and "Task Complete" use the process of the screen. In FileMaker the Blast, Tap
    /// and Finishing filters showed the Weld lines. A canceled job leaves the queue.
    /// </summary>
    [Fact]
    public async Task The_filters_use_the_process_of_the_screen_and_a_canceled_job_leaves_the_queue()
    {
        Assert.Equal(["1007 BRENT", "1007 BRENT2"], (await Queue("weld", "?q=1007")).Select(r => $"{r.JobId} {r.ProductId}"));
        Assert.Equal(["KC0015", "KC0015"], (await Queue("weld", "?product=kc0015")).Select(r => r.ProductId));
        foreach (var station in new[] { "blast", "tap" })
        {
            Assert.Empty(await Queue(station, "?product=BRENT"));
            Assert.Empty(await Queue(station, "?q=1007"));
            Assert.All(await Queue(station, "?show_completed=true&product=BRENT"), r => Assert.Equal(Stations.FromKey(station), r.Task));
        }
        Assert.Equal(["1014 BRENT"], (await Queue("finishing", "?q=1014")).Select(r => $"{r.JobId} {r.ProductId}"));
        Assert.Empty(await Queue("weld", "?status=On%20Hold"));

        var job = await _server.Http.GetFromJsonAsync<JobDetail>("/api/v1/jobs/1007", ApiJson.Options);
        var cancel = await _server.Http.PostAsJsonAsync("/api/v1/jobs/1007/cancel", new CancelCommand("Test", job!.Version), ApiJson.Options);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        Assert.Empty(await Queue("weld", "?q=1007"));
    }

    /// <summary>
    /// T-07-21, BR-STATION-05: start records the time and the quantity of the line; the process comes from the task.
    /// Resume records the time without a quantity. T-07-23: pause closes the one open record.
    /// </summary>
    [Fact]
    public async Task Start_pause_and_resume_record_the_time_entries_of_the_task()
    {
        var id = TaskId(1014, "BRENT2", "Brake");
        var ready = await Task(id);
        Assert.Equal([TaskActions.Start], ready.AllowedActions.Except([TimeActions.EditTimes]));
        Assert.Equal((6, "Brake Profile 2", "Second Test Brake Profile"), (ready.PartQuantity, ready.Panel.ProfileId, ready.Panel.ProfileDescription));

        var started = await Run(id, TaskActions.Start, operatorId: 2);
        Assert.Equal((TaskStates.InWork, "Brake"), (started.TaskStatus, started.LineAt));
        Assert.Equal([TaskActions.Pause, TaskActions.Complete], started.AllowedActions.Except([TimeActions.EditTimes]));
        Assert.True(started.Version > ready.Version);
        var entry = Assert.Single(started.Times);
        Assert.Equal((6, null, null, "Operator 2"), (entry.Quantity, entry.TimeStop, entry.ElapsedSeconds, entry.RecordedBy));
        var row = _server.Scoped(db => db.TaskTimes.Single(t => t.Id == entry.Id));
        Assert.Equal((1014, "BRENT2", "Brake", 2L), (row.JobId, row.ProductId, row.ProcessId, row.RecordedByUserId));
        Assert.Equal(TaskStates.InWork, (await Queue("brake")).Single(r => r.TaskId == id).TaskStatus);

        var paused = await Run(id, TaskActions.Pause);
        Assert.Equal(TaskStates.Paused, paused.TaskStatus);
        Assert.Equal([TaskActions.Resume], paused.AllowedActions.Except([TimeActions.EditTimes]));
        var closed = Assert.Single(paused.Times);
        Assert.NotNull(closed.TimeStop);
        Assert.Equal((closed.TimeStop!.Value - closed.TimeStart).TotalSeconds, closed.ElapsedSeconds!.Value, 6);
        Assert.Equal(closed.ElapsedSeconds!.Value, paused.ActualSeconds, 6);
        Assert.Equal(0, OpenEntries(1014, "BRENT2", "Brake"));

        var resumed = await Run(id, TaskActions.Resume);
        Assert.Equal(TaskStates.InWork, resumed.TaskStatus);
        Assert.Equal(2, resumed.Times.Count);
        Assert.Null(resumed.Times[1].Quantity);
        Assert.Equal(1, OpenEntries(1014, "BRENT2", "Brake"));

        // BR-TIME-07: the actual time is the sum of the closed entries.
        await System.Threading.Tasks.Task.Delay(20);
        var twice = await Run(id, TaskActions.Pause);
        Assert.Equal(twice.Times.Sum(t => t.ElapsedSeconds!.Value), twice.ActualSeconds, 6);
        Assert.True(twice.ActualSeconds > twice.Times[0].ElapsedSeconds!.Value + 0.01);
    }

    /// <summary>T-07-22, BR-STATION-04: the refusals of each command. A refusal changes nothing and gives the task as it is now.</summary>
    [Fact]
    public async Task Each_command_is_refused_when_its_rule_does_not_permit_it()
    {
        var id = TaskId(1014, "BRENT2", "Brake");
        // Pause, complete and resume of a Ready task.
        foreach (var action in new[] { TaskActions.Pause, TaskActions.Complete, TaskActions.Resume })
        {
            var refused = await AssertRefused(await Post(id, action, (await Task(id)).Version), ErrorCodes.InvalidTaskState);
            Assert.StartsWith($"You cannot {action} this task: its Brake status is \"Ready\"", refused.Detail);
            Assert.Equal(TaskStates.Ready, refused.Current!.TaskStatus);
        }

        // A task that waits: the line is at a different station.
        var weld = TaskId(1014, "BRENT2", "Weld");
        var waiting = await Task(weld);
        Assert.Equal(("Brake", TaskStates.Waiting), (waiting.LineAt, waiting.TaskStatus));
        Assert.Empty(waiting.AllowedActions.Except([TimeActions.EditTimes]));
        var at = await AssertRefused(await Post(weld, TaskActions.Start, waiting.Version), ErrorCodes.InvalidTaskState);
        Assert.Equal("The line BRENT2 of job 1014 is at Brake, not at Weld.", at.Detail);

        // The laser task is not a task of a station queue.
        var laser = TaskId(1018, "BRENT", "Laser");
        await AssertRefused(await Post(laser, TaskActions.Start, (await Task(laser)).Version), ErrorCodes.InvalidTaskState);

        // A job that is not In Progress.
        await _server.WithDbAsync(async db =>
        {
            (await db.Jobs.SingleAsync(j => j.JobId == 1014)).JobStatusId = JobStates.OnHold;
            await db.SaveChangesAsync();
        });
        var onHold = await Task(id);
        Assert.Empty(onHold.AllowedActions.Except([TimeActions.EditTimes]));
        var state = await AssertRefused(await Post(id, TaskActions.Start, onHold.Version), ErrorCodes.InvalidJobState);
        Assert.Equal("Job 1014 cannot start at Brake: its status is \"On Hold\", not \"In Progress\".", state.Detail);

        // An old version, and no operator.
        await _server.WithDbAsync(async db =>
        {
            (await db.Jobs.SingleAsync(j => j.JobId == 1014)).JobStatusId = JobStates.InProgress;
            await db.SaveChangesAsync();
        });
        var stale = await AssertRefused(await Post(id, TaskActions.Start, onHold.Version - 1), ErrorCodes.StaleVersion);
        Assert.Equal(onHold.Version, stale.Current!.Version);
        var noOperator = await Post(id, TaskActions.Start, onHold.Version, operatorId: null);
        Assert.Equal(HttpStatusCode.BadRequest, noOperator.StatusCode);
        Assert.Equal(0, _server.Scoped(db => db.TaskTimes.Count(t => t.JobId == 1014 && t.TimeStop == null)));
        Assert.Equal(TaskStates.Ready, (await Task(id)).TaskStatus);

        // Pause of a task whose open entry is missing (an entry closed by hand).
        await Run(id, TaskActions.Start);
        await _server.WithDbAsync(async db =>
        {
            (await db.TaskTimes.SingleAsync(t => t.JobId == 1014 && t.TimeStop == null)).TimeStop = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });
        var noEntry = await AssertRefused(await Post(id, TaskActions.Pause, (await Task(id)).Version), TaskErrorCodes.NoOpenEntry);
        Assert.Equal("The Brake task of BRENT2 in job 1014 has no open time entry.", noEntry.Detail);
        Assert.Empty((await Task(id)).AllowedActions.Except([TimeActions.EditTimes]));
    }

    /// <summary>T-05-11: two starts of one task at the same time give one winner and one open time entry.</summary>
    [Fact]
    public async Task Two_starts_of_one_task_at_the_same_time_give_one_winner()
    {
        var id = TaskId(1015, "BRENT2", "Brake");
        var version = (await Task(id)).Version;
        var responses = await System.Threading.Tasks.Task.WhenAll(Post(id, TaskActions.Start, version, 1), Post(id, TaskActions.Start, version, 2));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order());
        // The second start waited for the first one and then saw its result: a newer version of the task, now In Work.
        var loser = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        var problem = await AssertRefused(loser, ErrorCodes.StaleVersion);
        Assert.Equal(TaskStates.InWork, problem.Current!.TaskStatus);
        Assert.Equal(1, OpenEntries(1015, "BRENT2", "Brake"));
        Assert.Equal(1, _server.Scoped(db => db.TaskTimes.Count(t => t.JobId == 1015 && t.ProductId == "BRENT2" && t.ProcessId == "Brake")));
    }

    /// <summary>
    /// The gate: a station command sends the version of the task. Two stations that work on different lines of one job
    /// do not refuse each other, and the job keeps its version for a header edit.
    /// </summary>
    [Fact]
    public async Task Two_stations_on_different_lines_of_one_job_do_not_refuse_each_other()
    {
        var job = await _server.Http.GetFromJsonAsync<JobDetail>("/api/v1/jobs/1014", ApiJson.Options);
        var brake = await Task(TaskId(1014, "BRENT2", "Brake"));
        var finishing = await Task(TaskId(1014, "BRENT", "Finishing"));

        Assert.Equal(HttpStatusCode.OK, (await Post(brake.TaskId, TaskActions.Start, brake.Version)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(finishing.TaskId, TaskActions.Start, finishing.Version)).StatusCode);
        var after = await Task(brake.TaskId);
        Assert.Equal(HttpStatusCode.OK, (await Post(brake.TaskId, TaskActions.Complete, after.Version)).StatusCode);
        var other = await Task(finishing.TaskId);
        Assert.Equal(HttpStatusCode.OK, (await Post(finishing.TaskId, TaskActions.Pause, other.Version)).StatusCode);

        var now = await _server.Http.GetFromJsonAsync<JobDetail>("/api/v1/jobs/1014", ApiJson.Options);
        Assert.Equal(job!.Version, now!.Version);
    }

    /// <summary>
    /// T-07-24, BR-STATION-07: complete closes the time record, and the next task of the line becomes Ready: the line
    /// leaves this queue and arrives in the next one. T-07-25, T-07-10, BR-JOB-09: the job is Completed only after its
    /// last line, and then leaves the Master Job Queue.
    /// </summary>
    [Fact]
    public async Task Complete_moves_the_line_to_its_next_station_and_the_last_task_completes_the_job()
    {
        var brake = TaskId(1014, "BRENT2", "Brake");
        await Run(brake, TaskActions.Start);
        var done = await Run(brake, TaskActions.Complete);
        Assert.Equal((TaskStates.Completed, "Weld"), (done.TaskStatus, done.LineAt));
        Assert.Empty(done.AllowedActions.Except([TimeActions.EditTimes]));
        Assert.NotNull(Assert.Single(done.Times).TimeStop);
        Assert.Equal(0, OpenEntries(1014, "BRENT2", "Brake"));
        Assert.Equal("Weld", done.Lines.Single(l => l.ProductId == "BRENT2").Status);
        Assert.Equal(["Brake", TaskStates.Completed, "Finishing", "Weld"], done.Lines.Select(l => l.Status).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(await Queue("brake"), r => r is { JobId: 1014, ProductId: "BRENT2" });
        Assert.Contains(await Queue("brake", "?show_completed=true"), r => r is { JobId: 1014, ProductId: "BRENT2" });
        Assert.Equal(TaskStates.Ready, (await Queue("weld")).Single(r => r is { JobId: 1014, ProductId: "BRENT2" }).TaskStatus);

        // The remaining tasks of the job, one station after the other. The job stays In Progress until the last one.
        string[] steps = ["BRENT2 Weld", "BRENT2 Blast", "BRENT2 Tap", "BRENT2 Finishing", "BRENT Finishing", "KC0016 Brake"];
        foreach (var step in steps)
        {
            var (part, station) = (step.Split(' ')[0], step.Split(' ')[1]);
            Assert.Contains(await Queue(station.ToLowerInvariant()), r => r is { JobId: 1014 } && r.ProductId == part);
            Assert.Equal(JobStates.InProgress, JobStatus(1014));
            var id = TaskId(1014, part, station);
            await Run(id, TaskActions.Start);
            await Run(id, TaskActions.Complete);
        }
        Assert.Equal(JobStates.Completed, JobStatus(1014));
        Assert.All(_server.Scoped(db => db.SubJobs.Where(l => l.JobId == 1014).ToList()), l => Assert.NotNull(l.CompletedAt));
        var last = await Task(TaskId(1014, "KC0016", "Brake"));
        Assert.Null(last.LineAt);
        Assert.All(last.Lines, l => Assert.Equal(TaskStates.Completed, l.Status));

        var master = await _server.Http.GetFromJsonAsync<List<JobListRow>>("/api/v1/jobs?view=master", ApiJson.Options);
        Assert.DoesNotContain(master!, j => j.JobId == 1014);
        var refused = await AssertRefused(await Post(last.TaskId, TaskActions.Start, last.Version), ErrorCodes.InvalidTaskState);
        Assert.Equal("The line KC0016 of job 1014 is complete.", refused.Detail);
    }

    /// <summary>The app flow on the server: the laser completes job 1018, and its lines arrive in the Brake queue.</summary>
    [Fact]
    public async Task A_job_that_the_laser_completes_arrives_in_the_station_queues()
    {
        foreach (var action in new[] { LaserActions.Start, LaserActions.Complete })
        {
            var job = await _server.Http.GetFromJsonAsync<JobDetail>("/api/v1/jobs/1018", ApiJson.Options);
            var response = await _server.Http.PostAsJsonAsync($"/api/v1/jobs/1018/laser/{action}", new LaserCommand(job!.Version, 1), ApiJson.Options);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        // The routing order is the process sequence (D-20): each of the three parts goes to the brake first. Part 10002
        // has no step after the laser, so its line is complete.
        Assert.Equal(["BRENT", "BRENT2", "KC0016"], (await Queue("brake", "?q=1018")).Select(r => r.ProductId));
        Assert.Empty(await Queue("finishing", "?q=1018"));
        Assert.True(_server.Scoped(db => db.SubJobs.Single(l => l.JobId == 1018 && l.ProductId == "10002").CompletedAt != null));
        Assert.All(await Queue("brake", "?q=1018"), r => Assert.Equal(JobStates.InProgress, r.JobStatusId));
    }

    /// <summary>
    /// T-05-14: a change event names the station queue and the ids, and carries no job data. A complete also names the
    /// next station. A refusal sends nothing.
    /// </summary>
    [Fact]
    public async Task A_change_event_has_the_process_and_the_ids()
    {
        var events = new ConcurrentQueue<QueueChanged>();
        var raw = new ConcurrentQueue<string>();
        await using var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(_server.Http.BaseAddress!, ApiRoutes.Hub), options =>
            {
                options.HttpMessageHandlerFactory = _ => _server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
            })
            .AddJsonProtocol(options => ApiJson.Configure(options.PayloadSerializerOptions))
            .Build();
        hub.On<QueueChanged>(ApiRoutes.QueueChanged, events.Enqueue);
        hub.On<System.Text.Json.JsonElement>(ApiRoutes.QueueChanged, e => raw.Enqueue(e.GetRawText()));
        await hub.StartAsync();

        var brake = TaskId(1014, "BRENT2", "Brake");
        await Run(brake, TaskActions.Start);
        await WaitFor(() => events.Count >= 2);
        Assert.Equal([new QueueChanged("brake", 1014, brake), new QueueChanged(ChangeScopes.Jobs, 1014)], events.ToArray());
        Assert.All(raw, json => Assert.DoesNotContain("status", json));
        Assert.All(raw, json => Assert.Equal(["job_id", "scope", "task_id"],
            System.Text.Json.JsonDocument.Parse(json).RootElement.EnumerateObject().Select(p => p.Name).Order()));

        events.Clear();
        await AssertRefused(await Post(brake, TaskActions.Start, (await Task(brake)).Version), ErrorCodes.InvalidTaskState);
        await Run(brake, TaskActions.Complete);
        await WaitFor(() => events.Count >= 3);
        await System.Threading.Tasks.Task.Delay(300);
        Assert.Equal(
            [new QueueChanged("brake", 1014, brake), new QueueChanged(ChangeScopes.Jobs, 1014), new QueueChanged("weld", 1014, TaskId(1014, "BRENT2", "Weld"))],
            events.ToArray());
    }

    // ---------------------------------------------------------------------------------------------------------------

    private long TaskId(int jobId, string productId, string processId) =>
        _server.Scoped(db => db.SubJobTasks.Single(t => t.JobId == jobId && t.ProductId == productId && t.ProcessId == processId).Id);

    private int OpenEntries(int jobId, string productId, string processId) =>
        _server.Scoped(db => db.TaskTimes.Count(t => t.JobId == jobId && t.ProductId == productId && t.ProcessId == processId && t.TimeStop == null));

    private string JobStatus(int jobId) => _server.Scoped(db => db.Jobs.Single(j => j.JobId == jobId).JobStatusId ?? "");

    private async Task<List<StationQueueRow>> Queue(string station, string query = "") =>
        (await _server.Http.GetFromJsonAsync<List<StationQueueRow>>($"/api/v1/stations/{station}/queue{query}", ApiJson.Options))!;

    private async Task<StationTask> Task(long taskId) =>
        (await _server.Http.GetFromJsonAsync<StationTask>($"/api/v1/tasks/{taskId}", ApiJson.Options))!;

    private Task<HttpResponseMessage> Post(long taskId, string action, int version, long? operatorId = 1) =>
        _server.Http.PostAsJsonAsync($"/api/v1/tasks/{taskId}/{action}", new TaskCommand(version, operatorId), ApiJson.Options);

    private async Task<StationTask> Run(long taskId, string action, long operatorId = 1)
    {
        var response = await Post(taskId, action, (await Task(taskId)).Version, operatorId);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{action} {taskId}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<StationTask>(ApiJson.Options))!;
    }

    private static async Task<ApiProblem<StationTask>> AssertRefused(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ApiProblem<StationTask>>(ApiJson.Options))!;
        Assert.Equal(code, problem.Code);
        return problem;
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) await System.Threading.Tasks.Task.Delay(50);
        Assert.True(condition());
    }
}
