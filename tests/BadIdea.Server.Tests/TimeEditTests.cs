using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using BadIdea.Contracts;
using BadIdea.Server.Data;
using BadIdea.Server.Times;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BadIdea.Server.Tests;

/// <summary>
/// #10: the time editor (OP-TIME-01, BR-TIME-11), the averages and the estimates of the station tasks (OP-TIME-02,
/// BR-TIME-06, BR-TIME-08). In the export, part BRENT2 has 8 closed Brake records: 2494 seconds for 76 parts. Job 1006
/// is past the laser; its line BRENT has three closed Brake records (the first, of quantity 4, from 11:44:11 to 11:46:15
/// on 04/12/2024).
/// </summary>
public sealed class TimeEditTests : IDisposable
{
    private readonly TestHost _server = new();

    public void Dispose() => _server.Dispose();

    /// <summary>
    /// T-07-28: the average of a part for a process (sum of the times / sum of the quantities, closed records only, in
    /// full seconds); a quantity of 0 gives no average; the estimate is the average x the quantity of the line; the laser
    /// task has no estimate.
    /// </summary>
    [Fact]
    public async Task The_average_and_the_estimate_of_a_station_task()
    {
        var averages = await Get<List<ProcessAverage>>("products/BRENT2/averages");
        Assert.Equal(["Brake 33", "Weld 17", "Blast 0", "Tap 17", "Finishing 0"], averages.Select(a => $"{a.ProcessId} {a.AverageSeconds}"));
        Assert.Equal(Math.Round(2494 / 76.0), averages[0].AverageSeconds);
        Assert.Equal(["Brake 86", "Weld 18", "Blast 1", "Tap ", "Finishing 1"], // Finishing: 3 s / 6 = 0.5, rounded up as in FileMaker
            (await Get<List<ProcessAverage>>("products/BRENT/averages")).Select(a => $"{a.ProcessId} {a.AverageSeconds}"));
        Assert.Equal(HttpStatusCode.NotFound, (await _server.Http.GetAsync("/api/v1/products/NOPART/averages")).StatusCode);

        // The task of the line BRENT2 of job 1015 at the brake: 6 parts.
        var brake = TaskId(1015, "BRENT2", "Brake");
        var task = await Task(brake);
        Assert.Equal((33.0, 6, 198.0), (task.AverageSeconds, task.PartQuantity, task.EstimatedSeconds));

        // An open record does not count: a start of 1014 BRENT2 adds a record of 6 parts without a stop.
        await Run(TaskId(1014, "BRENT2", "Brake"), TaskActions.Start);
        Assert.Equal(33.0, (await Task(brake)).AverageSeconds);

        // A sum of quantities of 0: no average and no estimate. No records: none too.
        await _server.WithDbAsync(async db =>
        {
            await db.TaskTimes.Where(t => t.ProductId == "KC0016" && t.ProcessId == "Brake").ExecuteUpdateAsync(s => s.SetProperty(t => t.Quantity, 0));
        });
        var kc = await Task(TaskId(1015, "KC0016", "Brake"));
        Assert.Equal((null, null), (kc.AverageSeconds, kc.EstimatedSeconds));
        var weld = await Task(TaskId(1015, "KC0015", "Weld"));
        Assert.Equal((null, null), (weld.AverageSeconds, weld.EstimatedSeconds));

        // The laser task: no estimate, also with an average (BR-TIME-08). The laser has its own estimate per sheet.
        var laser = await Task(TaskId(1018, "BRENT", "Laser"));
        Assert.Null(laser.EstimatedSeconds);
        Assert.Null(TimeQueries.Estimate(120, Process.Laser, 4));
        Assert.Equal(480.0, TimeQueries.Estimate(120, Stations.Brake, 4));
    }

    /// <summary>
    /// T-07-26 (without the role and audit parts): a correct edit is saved, and the actual time, the average and the
    /// estimate change; a stop before the start is refused, and the other wrong values too. The editor cannot set the
    /// stop of an open record. The station allows the edit always; the laser after the laser step.
    /// </summary>
    [Fact]
    public async Task A_correct_edit_is_saved_and_a_stop_before_the_start_is_refused()
    {
        var brake = TaskId(1006, "BRENT", "Brake");
        var before = await Task(brake);
        Assert.Contains(TimeActions.EditTimes, before.AllowedActions); // a completed task: the edit is still there
        Assert.Equal(TaskStates.Completed, before.TaskStatus);
        var entry = before.Times[0];
        Assert.Equal((new DateTime(2024, 4, 12, 11, 44, 11, DateTimeKind.Utc), 4, 124.0), (entry.TimeStart, entry.Quantity, entry.ElapsedSeconds));
        var average = (await Get<List<ProcessAverage>>("products/BRENT/averages"))[0].AverageSeconds;

        // One minute more, and a quantity of 5.
        var stop = entry.TimeStop!.Value.AddMinutes(1);
        var response = await Patch($"time-entries/{entry.Id}", new TimeEntryEdit(entry.Version, entry.TimeStart, stop, 5));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var after = (await response.Content.ReadFromJsonAsync<StationTask>(ApiJson.Options))!;
        var saved = after.Times.Single(t => t.Id == entry.Id);
        Assert.Equal((stop, 5, 184.0, entry.Version + 1), (saved.TimeStop, saved.Quantity, saved.ElapsedSeconds, saved.Version));
        Assert.Equal(before.ActualSeconds + 60, after.ActualSeconds, 6);
        Assert.Equal(Math.Round((1971.0 + 60) / 24), after.AverageSeconds); // 23 parts + 1
        Assert.NotEqual(average, after.AverageSeconds);
        // The other Brake tasks of the part get the new average and estimate too: job 1014 has 4 of BRENT.
        var other = await Task(TaskId(1014, "BRENT", "Brake"));
        Assert.Equal((after.AverageSeconds, after.AverageSeconds * 4), (other.AverageSeconds, other.EstimatedSeconds));

        var current = (await Task(brake)).Times.Single(t => t.Id == entry.Id);
        async Task Refused(TimeEntryEdit edit, HttpStatusCode status, string code, string? field = null)
        {
            var refusal = await Patch($"time-entries/{entry.Id}", edit);
            Assert.True(refusal.StatusCode == status, $"{edit}: {(int)refusal.StatusCode} {await refusal.Content.ReadAsStringAsync()}");
            var problem = (await refusal.Content.ReadFromJsonAsync<ApiProblem<TaskTimeEntry>>(ApiJson.Options))!;
            Assert.Equal(code, problem.Code);
            if (field is not null) Assert.Equal([new FieldError(field.Split(':')[0], field.Split(':')[1])], problem.Errors);
        }
        await Refused(new TimeEntryEdit(current.Version, current.TimeStart, current.TimeStart.AddSeconds(-1), 4),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, $"time_stop:{TimeErrorCodes.StopBeforeStart}");
        await Refused(new TimeEntryEdit(current.Version, current.TimeStart, null, 4),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, $"time_stop:{TimeErrorCodes.StopRequired}");
        await Refused(new TimeEntryEdit(current.Version, null, current.TimeStop, 4),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, $"time_start:{TimeErrorCodes.StartRequired}");
        await Refused(new TimeEntryEdit(current.Version, current.TimeStart, DateTime.UtcNow.AddHours(1), 4),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, $"time_stop:{TimeErrorCodes.TimeInFuture}");
        await Refused(new TimeEntryEdit(current.Version, current.TimeStart, current.TimeStop, -1),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, $"quantity:{TimeErrorCodes.QuantityNegative}");
        await Refused(new TimeEntryEdit(null, current.TimeStart, current.TimeStop, 4), HttpStatusCode.BadRequest, ErrorCodes.BadRequest);
        Assert.Equal(HttpStatusCode.NotFound, (await Patch("time-entries/999999", new TimeEntryEdit(1, current.TimeStart, current.TimeStop, 4))).StatusCode);
        Assert.Equal(current, (await Task(brake)).Times.Single(t => t.Id == entry.Id)); // nothing changed

        // An open record: the start can change; a stop is refused, because Pause or Complete sets it.
        var open = await Run(TaskId(1014, "BRENT2", "Brake"), TaskActions.Start);
        var running = open.Times.Single();
        var earlier = running.TimeStart.AddMinutes(-5);
        var edited = await Patch($"time-entries/{running.Id}", new TimeEntryEdit(running.Version, earlier, null, 6));
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        Assert.Equal((earlier, null), ((await Task(open.TaskId)).Times.Single().TimeStart, (await Task(open.TaskId)).Times.Single().TimeStop));
        var withStop = await Patch($"time-entries/{running.Id}", new TimeEntryEdit(running.Version + 1, earlier, DateTime.UtcNow.AddSeconds(-1), 6));
        Assert.Equal(HttpStatusCode.Conflict, withStop.StatusCode);
        Assert.Equal(TimeErrorCodes.EntryIsOpen, (await withStop.Content.ReadFromJsonAsync<ApiProblem<TaskTimeEntry>>(ApiJson.Options))!.Code);
        Assert.Equal(1, _server.Scoped(db => db.TaskTimes.Count(t => t.Id == running.Id && t.TimeStop == null)));
    }

    /// <summary>T-05-05, the time part: the second edit with the same version is refused with the record as it is now.</summary>
    [Fact]
    public async Task The_second_edit_with_the_same_version_is_refused()
    {
        var entry = (await Task(TaskId(1006, "BRENT", "Brake"))).Times[0];
        var first = await Patch($"time-entries/{entry.Id}", new TimeEntryEdit(entry.Version, entry.TimeStart.AddSeconds(-30), entry.TimeStop, 4));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var second = await Patch($"time-entries/{entry.Id}", new TimeEntryEdit(entry.Version, entry.TimeStart.AddSeconds(-60), entry.TimeStop, 4));
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var problem = (await second.Content.ReadFromJsonAsync<ApiProblem<TaskTimeEntry>>(ApiJson.Options))!;
        Assert.Equal(ErrorCodes.StaleVersion, problem.Code);
        Assert.Equal((entry.Id, entry.Version + 1, entry.TimeStart.AddSeconds(-30)), (problem.Current!.Id, problem.Current.Version, problem.Current.TimeStart));

        // The same for a laser run.
        var run = (await Job(1006)).LaserRuns[0];
        Assert.Equal(HttpStatusCode.OK, (await Patch($"laser-runs/{run.Id}", new TimeEntryEdit(run.Version, run.TimeStart.AddSeconds(-30), run.TimeStop, null))).StatusCode);
        var stale = await Patch($"laser-runs/{run.Id}", new TimeEntryEdit(run.Version, run.TimeStart.AddSeconds(-60), run.TimeStop, null));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var laserProblem = (await stale.Content.ReadFromJsonAsync<ApiProblem<LaserRun>>(ApiJson.Options))!;
        Assert.Equal((ErrorCodes.StaleVersion, run.Version + 1, run.TimeStart.AddSeconds(-30)),
            (laserProblem.Code, laserProblem.Current!.Version, laserProblem.Current.TimeStart));
    }

    /// <summary>
    /// UI-07: the laser runs can be edited after the laser step is complete, as in FileMaker. A correction changes the
    /// actual laser time, the average per sheet and the estimate. A laser run has no quantity.
    /// </summary>
    [Fact]
    public async Task A_laser_run_can_be_edited_after_the_laser_step()
    {
        var job = await Job(1006);
        Assert.Equal(TaskStates.Completed, job.LaserStatus);
        Assert.Contains(TimeActions.EditTimes, job.AllowedActions);
        var run = job.LaserRuns[0];
        var response = await Patch($"laser-runs/{run.Id}", new TimeEntryEdit(run.Version, run.TimeStart.AddMinutes(-2), run.TimeStop, null));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var after = (await response.Content.ReadFromJsonAsync<JobDetail>(ApiJson.Options))!;
        Assert.Equal(job.ActualLaserSeconds + 120, after.ActualLaserSeconds, 6);
        Assert.NotEqual(job.LaserTimePerSheetSeconds, after.LaserTimePerSheetSeconds);
        Assert.Equal(after.LaserTimePerSheetSeconds * after.SheetsNeeded, after.EstimatedSeconds);
        var quantity = await Patch($"laser-runs/{run.Id}", new TimeEntryEdit(run.Version + 1, run.TimeStart, run.TimeStop, 3));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, quantity.StatusCode);
        Assert.Contains(TimeErrorCodes.QuantityNotAllowed, await quantity.Content.ReadAsStringAsync());
        var early = await Patch($"laser-runs/{run.Id}", new TimeEntryEdit(run.Version + 1, run.TimeStart, run.TimeStart.AddSeconds(-1), null));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, early.StatusCode);
        Assert.Contains(TimeErrorCodes.StopBeforeStart, await early.Content.ReadAsStringAsync());

        // Job 1018 at the laser: no edit while the laser step is not complete.
        Assert.DoesNotContain(TimeActions.EditTimes, (await Job(1018)).AllowedActions);
        var started = await Send<JobDetail>(HttpMethod.Post, "jobs/1018/laser/start", new LaserCommand((await Job(1018)).Version, 1));
        Assert.DoesNotContain(TimeActions.EditTimes, started.AllowedActions);
        var open = started.LaserRuns.Single();
        var refused = await Patch($"laser-runs/{open.Id}", new TimeEntryEdit(open.Version, open.TimeStart.AddMinutes(-1), null, null));
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(ErrorCodes.InvalidTaskState, (await refused.Content.ReadFromJsonAsync<ApiProblem<LaserRun>>(ApiJson.Options))!.Code);
    }

    /// <summary>A correction sends a change event to the queue of the process, with the ids: each client of that queue reads it again.</summary>
    [Fact]
    public async Task A_correction_sends_a_change_event_to_the_queue_of_its_process()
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

        var brake = TaskId(1006, "BRENT", "Brake");
        var entry = (await Task(brake)).Times[0];
        await Patch($"time-entries/{entry.Id}", new TimeEntryEdit(entry.Version, entry.TimeStart, entry.TimeStop!.Value.AddSeconds(10), 4));
        var run = (await Job(1006)).LaserRuns[0];
        await Patch($"laser-runs/{run.Id}", new TimeEntryEdit(run.Version, run.TimeStart, run.TimeStop!.Value.AddSeconds(-10), null));
        await Patch($"time-entries/{entry.Id}", new TimeEntryEdit(entry.Version, entry.TimeStart, entry.TimeStart.AddSeconds(-1), 4)); // refused: no event
        for (var i = 0; i < 100 && events.Count < 2; i++) await System.Threading.Tasks.Task.Delay(50);
        await System.Threading.Tasks.Task.Delay(300);
        Assert.Equal([new QueueChanged("brake", 1006, brake), new QueueChanged(ChangeScopes.Laser, 1006)], events.ToArray());
    }

    // ---------------------------------------------------------------------------------------------------------------

    private long TaskId(int jobId, string productId, string processId) =>
        _server.Scoped(db => db.SubJobTasks.Single(t => t.JobId == jobId && t.ProductId == productId && t.ProcessId == processId).Id);

    private async Task<T> Get<T>(string path) => (await _server.Http.GetFromJsonAsync<T>($"/api/v1/{path}", ApiJson.Options))!;

    private Task<StationTask> Task(long taskId) => Get<StationTask>($"tasks/{taskId}");

    private Task<JobDetail> Job(int jobId) => Get<JobDetail>($"jobs/{jobId}");

    private Task<HttpResponseMessage> Patch(string path, TimeEntryEdit edit) =>
        _server.Http.PatchAsJsonAsync($"/api/v1/{path}", edit, ApiJson.Options);

    private async Task<StationTask> Run(long taskId, string action) =>
        await Send<StationTask>(HttpMethod.Post, $"tasks/{taskId}/{action}", new TaskCommand((await Task(taskId)).Version, 1));

    private async Task<T> Send<T>(HttpMethod method, string path, object body)
    {
        var response = await _server.Http.SendAsync(new HttpRequestMessage(method, $"/api/v1/{path}") { Content = JsonContent.Create(body, options: ApiJson.Options) });
        Assert.True(response.IsSuccessStatusCode, $"{method} {path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(ApiJson.Options))!;
    }
}
