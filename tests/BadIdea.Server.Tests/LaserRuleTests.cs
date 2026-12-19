using System.Net;
using System.Net.Http.Json;
using BadIdea.Contracts;
using BadIdea.Server.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BadIdea.Server.Tests;

/// <summary>Each test gets its own server and its own new SQLite file, seeded from the real export.</summary>
public sealed class LaserRuleTests : IDisposable
{
    // Demo jobs that the seed adds. 1018, 1019, 1021 and 1023 use Ventis 2; 1020 and 1022 use Ventis 1.
    private const int JobA = 1018;
    private const int JobB = 1019;

    private readonly string _folder = Directory.CreateTempSubdirectory("badidea-test-").FullName;
    private readonly WebApplicationFactory<Program> _server;
    private readonly HttpClient _http;

    public LaserRuleTests()
    {
        _server = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(host => host.UseSetting("Database:Path", Path.Combine(_folder, "test.db"))
                .UseSetting("Seed:DemoStations", "false")); // #13: the tests count the jobs of the export and of the laser demo
        _http = _server.CreateClient();
    }

    public void Dispose()
    {
        _server.Dispose();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task First_start_loads_the_export_with_the_FileMaker_numbers()
    {
        var job = await Job(1006);
        Assert.Equal((2, 75.0, 150.0, 334.0), // Job.calc.csv, ROWID 74
            (job.SheetsNeeded, job.LaserTimePerSheetSeconds, job.EstimatedSeconds, job.ActualLaserSeconds));

        var queue = await Queue();
        Assert.Equal([1018, 1019, 1020, 1021, 1022, 1023], queue.Select(r => r.JobId).Order());
        Assert.DoesNotContain(await Queue("?show_completed=true"), r => r.JobId >= 1018);
    }

    [Fact]
    public async Task Start_pause_resume_complete_records_time_and_moves_the_lines()
    {
        var started = await Run(JobA, LaserActions.Start);
        Assert.Equal((TaskStates.InWork, JobStates.InProgress), (started.LaserStatus, started.JobStatusId));
        Assert.Null(Assert.Single(started.LaserRuns).TimeStop);
        Assert.Equal("Operator 1", started.LaserRuns[0].RecordedBy);

        await Task.Delay(20);
        var paused = await Run(JobA, LaserActions.Pause);
        Assert.Equal((TaskStates.Paused, JobStates.InProgress), (paused.LaserStatus, paused.JobStatusId));
        Assert.True(Assert.Single(paused.LaserRuns).ElapsedSeconds > 0);

        var resumed = await Run(JobA, LaserActions.Resume);
        Assert.Equal(2, resumed.LaserRuns.Count);

        var completed = await Run(JobA, LaserActions.Complete);
        Assert.Equal(TaskStates.Completed, completed.LaserStatus);
        Assert.All(completed.LaserRuns, run => Assert.NotNull(run.TimeStop));
        Assert.DoesNotContain(completed.AllowedActions, a => a is LaserActions.Start or LaserActions.Resume or LaserActions.Pause or LaserActions.Complete);

        using var scope = _server.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDb>();
        Assert.All(await db.Lasers.ToListAsync(), laser => Assert.Null(laser.JobInWork));
        var open = await db.SubJobTasks.Where(t => t.JobId == JobA && t.TaskStatusId == TaskStates.Ready).ToListAsync();
        Assert.Equal(["BRENT", "BRENT2", "KC0016"], open.Select(t => t.ProductId).Order());
        Assert.All(open, task => Assert.Equal("Brake", task.ProcessId));
        // Product 10002 has no step after the laser, so its line is complete.
        Assert.NotNull((await db.SubJobs.SingleAsync(s => s.JobId == JobA && s.ProductId == "10002")).CompletedAt);

        await AssertRefused(await Post(JobA, LaserActions.Complete, completed.Version), ErrorCodes.InvalidTaskState);
    }

    [Fact]
    public async Task Busy_laser_refuses_a_second_job_and_gives_the_reason()
    {
        await Run(JobA, LaserActions.Start);
        var problem = await AssertRefused(await Post(JobB, LaserActions.Start, 1), ErrorCodes.LaserBusy);
        Assert.Contains("Ventis 2 already runs job 1018", problem.Detail);
        Assert.Equal(TaskStates.Ready, problem.Current!.LaserStatus);

        await Run(JobA, LaserActions.Pause);
        await Run(JobB, LaserActions.Start);
        var paused = await Job(JobA);
        await AssertRefused(await Post(JobA, LaserActions.Resume, paused.Version), ErrorCodes.LaserBusy);
        await Run(1020, LaserActions.Start); // the other laser is free
    }

    [Fact]
    public async Task Simultaneous_starts_on_one_laser_give_one_winner()
    {
        int[] jobs = [1018, 1019, 1021, 1023];
        var gate = new TaskCompletionSource();
        var requests = Enumerable.Range(0, 20).Select(async i =>
        {
            await gate.Task;
            return await Post(jobs[i % jobs.Length], LaserActions.Start, 1);
        }).ToList();
        gate.SetResult();
        var responses = await Task.WhenAll(requests);

        var winner = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        var winnerId = (await Read<JobDetail>(winner)).JobId;
        Assert.All(responses.Where(r => r != winner), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));

        using var scope = _server.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDb>();
        Assert.Equal(winnerId, (await db.LaserRuns.SingleAsync(r => r.TimeStop == null)).JobId);
        Assert.Equal(winnerId, (await db.Lasers.SingleAsync(l => l.LaserId == "Ventis 2")).JobInWork);
    }

    [Fact]
    public async Task Database_index_refuses_a_second_open_run_without_the_guard()
    {
        using var scope = _server.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDb>();
        db.Add(new LaserRunRow { JobId = JobA, LaserId = "Ventis 2", TimeStart = DateTime.UtcNow });
        await db.SaveChangesAsync();
        db.Add(new LaserRunRow { JobId = JobB, LaserId = "Ventis 2", TimeStart = DateTime.UtcNow });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Stale_version_is_refused_and_changes_nothing()
    {
        await Run(JobA, LaserActions.Start); // version 1 -> 2
        var problem = await AssertRefused(await Post(JobA, LaserActions.Pause, 1), ErrorCodes.StaleVersion);
        Assert.Equal((2, TaskStates.InWork), (problem.Current!.Version, problem.Current.LaserStatus));
        Assert.Equal(2, (await Job(JobA)).Version);
    }

    private async Task<JobDetail> Job(int jobId) =>
        (await _http.GetFromJsonAsync<JobDetail>($"/api/v1/jobs/{jobId}", ApiJson.Options))!;

    private async Task<List<LaserQueueRow>> Queue(string query = "") =>
        (await _http.GetFromJsonAsync<List<LaserQueueRow>>("/api/v1/laser-queue" + query, ApiJson.Options))!;

    private Task<HttpResponseMessage> Post(int jobId, string action, int version) =>
        _http.PostAsJsonAsync($"/api/v1/jobs/{jobId}/laser/{action}", new LaserCommand(version, 1), ApiJson.Options);

    private async Task<JobDetail> Run(int jobId, string action)
    {
        var response = await Post(jobId, action, (await Job(jobId)).Version);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await Read<JobDetail>(response);
    }

    private static async Task<ApiProblem<JobDetail>> AssertRefused(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await Read<ApiProblem<JobDetail>>(response);
        Assert.Equal(code, problem.Code);
        return problem;
    }

    private static async Task<T> Read<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(ApiJson.Options))!;
}
