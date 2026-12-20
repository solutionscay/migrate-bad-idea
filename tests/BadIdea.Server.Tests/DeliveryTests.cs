using System.Diagnostics;
using Process = BadIdea.Server.Data.Process;
using System.Net.Http.Json;
using BadIdea.Contracts;
using BadIdea.Server.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BadIdea.Server.Tests;

/// <summary>
/// The demo delivery (#13): the work that each screen has after the first start, the reset command of the server, and
/// the large data set that the reset can add.
/// </summary>
public class DeliveryTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Now); // the shop day of a test server without Shop:TimeZone (#11)

    /// <summary>
    /// After the first start: a job in Entry that a person can release, the laser demo jobs, and at each station a job
    /// that waits there, scheduled for today (the schedule that the current station queues show).
    /// </summary>
    [Fact]
    public async Task The_first_start_has_work_in_Entry_on_the_laser_and_at_each_station_scheduled_for_today()
    {
        using var server = new TestHost(("Seed:DemoStations", "true"));

        var entry = await server.Http.GetFromJsonAsync<List<JobListRow>>("/api/v1/jobs?view=entry&any_status=true", ApiJson.Options);
        var ready = Assert.Single(entry!, j => j.JobId > 1023 && j.JobStatusId == JobStates.Entry);
        Assert.Equal("Demo: ready to release", ready.Description);
        var waiting = server.Scoped(db => db.Jobs.Where(j => j.JobId > ready.JobId).ToDictionary(j => j.Description!, j => j.JobId));

        var laser = await server.Http.GetFromJsonAsync<List<LaserQueueRow>>("/api/v1/laser-queue", ApiJson.Options);
        Assert.Equal([1018, 1019, 1020, 1021, 1022, 1023], laser!.Select(r => r.JobId).Order());

        foreach (var station in Stations.All)
        {
            var queue = await server.Http.GetFromJsonAsync<List<StationQueueRow>>($"/api/v1/stations/{station}/queue", ApiJson.Options);
            var demo = queue!.Where(r => r.JobId == waiting[$"Demo: waiting at {station}"]).ToList();
            Assert.True(demo.Count > 0, $"The {station} queue has the demo job that waits there.");
            Assert.All(demo, r => Assert.Equal(Today, r.ScheduleDate));
            Assert.All(demo, r => Assert.Equal(TaskStates.Ready, r.TaskStatus));
        }

        // The demo work is consistent with the rules: the laser is done, each line has one open task, and the job is
        // In Progress; the Entry job can be released.
        await server.WithDbAsync(async db =>
        {
            foreach (var job in await db.Jobs.Where(j => j.JobId > ready.JobId).ToListAsync())
            {
                Assert.Equal(JobStates.InProgress, job.JobStatusId);
                Assert.True(await db.LaserRuns.AnyAsync(r => r.JobId == job.JobId && r.TimeStop != null));
                var tasks = await db.SubJobTasks.Where(t => t.JobId == job.JobId).ToListAsync();
                Assert.All(tasks.Where(t => t.ProcessId == Process.Laser), t => Assert.Equal(TaskStates.Completed, t.TaskStatusId));
                foreach (var line in await db.SubJobs.Where(l => l.JobId == job.JobId).ToListAsync()) // a part with no route is done after the laser
                    Assert.Equal(line.CompletedAt is null ? 1 : 0, tasks.Count(t => t.ProductId == line.ProductId && t.TaskStatusId == TaskStates.Ready));
            }
        });
        var version = server.Scoped(db => db.Jobs.Single(j => j.JobId == ready.JobId).RowVersion);
        var release = await server.Http.PostAsJsonAsync($"/api/v1/jobs/{ready.JobId}/release", new ReleaseCommand(version), ApiJson.Options);
        Assert.True(release.IsSuccessStatusCode, await release.Content.ReadAsStringAsync());
    }

    /// <summary>
    /// "BadIdea.Server reset", run as a person runs it: it refuses while a server uses the database, and a second server
    /// on the same database does not start; a server that crashed leaves no lock; the reset loads the data of the first
    /// start again, without the changes; with --jobs N the database has N jobs; a wrong number is refused.
    /// </summary>
    [Fact]
    public async Task The_reset_command_loads_the_first_data_again_and_refuses_while_the_server_runs()
    {
        var folder = Directory.CreateTempSubdirectory("badidea-reset-").FullName;
        try
        {
            using (var server = new TestHost(folder))
            {
                await server.Http.GetAsync("/health"); // the server starts and opens the database
                await server.WithDbAsync(db => db.Jobs.Where(j => j.JobId == 1018).ExecuteUpdateAsync(s => s.SetProperty(j => j.Customer, "Changed")));

                var (refused, said) = await RunServerAsync(folder, "reset");
                Assert.Equal(2, refused);
                Assert.Contains("Stop the server first", said);
                Assert.Equal("Changed", Customer(folder, 1018)); // nothing was deleted

                // Nor does a second server start on the same database.
                (refused, said) = await RunServerAsync(folder);
                Assert.Equal(1, refused);
                Assert.Contains("Run only one server for each database file", said);
            }
            SqliteConnection.ClearAllPools();

            // A server that crashed leaves no lock: the reset works after it.
            using (var crashed = await StartServerAsync(folder))
            {
                crashed.Kill();
                await crashed.WaitForExitAsync();
            }
            SqliteConnection.ClearAllPools();

            var (exit, output) = await RunServerAsync(folder, "reset");
            Assert.True(exit == 0, output);
            Assert.Contains("Reset complete", output);
            Assert.Equal("Customer1, Inc", Customer(folder, 1018));
            Assert.Equal(23, Count(folder, "select count(*) from job")); // the export, the laser demo and the station demo

            (exit, output) = await RunServerAsync(folder, "reset", "--jobs", "300");
            Assert.True(exit == 0, output);
            Assert.Equal(300, Count(folder, "select count(*) from job"));

            (exit, output) = await RunServerAsync(folder, "reset", "--jobs", "many");
            Assert.Equal(2, exit);
            Assert.Contains("--jobs needs a number of jobs", output);
            Assert.Equal(300, Count(folder, "select count(*) from job"));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// The large data set has jobs at each step of the work, and each one keeps the rules: a job in Entry has no lines;
    /// an open job has one open task on each open line; a Completed job has only completed tasks and lines. The same
    /// number gives the same data.
    /// </summary>
    [Fact]
    public async Task The_large_data_set_has_jobs_at_each_step_and_keeps_the_rules()
    {
        using var server = new TestHost(("Seed:DemoStations", "true"));
        await server.WithDbAsync(async db => Assert.Equal(1000 - 23, await LargeData.AddJobsAsync(db, 1000, ShopToday(server))));

        await server.WithDbAsync(async db =>
        {
            Assert.Equal(1000, await db.Jobs.CountAsync());
            var statuses = await db.Jobs.GroupBy(j => j.JobStatusId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
            foreach (var status in new[] { JobStates.Entry, JobStates.InQueue, JobStates.InProgress, JobStates.Completed })
                Assert.True(statuses.Single(s => s.Key == status).Count >= 50, $"At least 50 jobs are {status}.");
            foreach (var station in Stations.All)
                Assert.True(await db.SubJobTasks.CountAsync(t => t.ProcessId == station && t.TaskStatusId == TaskStates.Ready) >= 50,
                    $"At least 50 lines wait at {station}.");

            var jobs = await db.Jobs.Where(j => j.JobId > 1029).ToDictionaryAsync(j => j.JobId);
            var lines = (await db.SubJobs.Where(l => l.JobId > 1029).ToListAsync()).ToLookup(l => l.JobId);
            var tasks = (await db.SubJobTasks.Where(t => t.JobId > 1029).ToListAsync()).ToLookup(t => (t.JobId, t.ProductId));
            foreach (var job in jobs.Values)
            {
                if (job.JobStatusId == JobStates.Entry) { Assert.Empty(lines[job.JobId]); continue; }
                Assert.NotEmpty(lines[job.JobId]);
                foreach (var line in lines[job.JobId])
                {
                    var open = tasks[(job.JobId, line.ProductId)].Count(t => t.TaskStatusId != TaskStates.Completed && t.TaskStatusId != TaskStates.Waiting);
                    Assert.Equal(line.CompletedAt is null ? 1 : 0, open);
                    if (job.JobStatusId == JobStates.Completed) Assert.NotNull(line.CompletedAt);
                }
                if (job.JobStatusId != JobStates.Completed) Assert.Contains(lines[job.JobId], l => l.CompletedAt is null);
            }
        });

        // The same number gives the same data.
        using var again = new TestHost(("Seed:DemoStations", "true"));
        await again.WithDbAsync(db => LargeData.AddJobsAsync(db, 1000, ShopToday(again)));
        string Fingerprint(TestHost host) => host.Scoped(db => string.Join(";", db.Jobs.OrderBy(j => j.JobId).AsEnumerable()
            .Select(j => $"{j.JobId} {j.JobStatusId} {j.Customer} {j.QuantityOrdered} {j.ProductId} {j.DueDate}")));
        Assert.Equal(Fingerprint(server), Fingerprint(again));
    }

    /// <summary>Runs the server program as a person does, with its own database, and returns its exit code and output.</summary>
    private static async Task<(int Exit, string Output)> RunServerAsync(string folder, params string[] args)
    {
        using var process = System.Diagnostics.Process.Start(Program(folder, args))!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        finally
        {
            if (!process.HasExited) process.Kill(); // a server that started when it should not have
        }
        return (process.ExitCode, await output + await errors);
    }

    /// <summary>Starts the server program and waits until /health answers.</summary>
    private static async Task<System.Diagnostics.Process> StartServerAsync(string folder)
    {
        var start = Program(folder);
        var port = FreePort();
        start.Environment["Urls"] = $"http://127.0.0.1:{port}";
        var process = System.Diagnostics.Process.Start(start)!;
        _ = process.StandardOutput.ReadToEndAsync();
        _ = process.StandardError.ReadToEndAsync();
        using var http = new HttpClient();
        for (var i = 0; i < 300; i++)
        {
            try
            {
                if ((await http.GetAsync($"http://127.0.0.1:{port}/health")).IsSuccessStatusCode) return process;
            }
            catch (HttpRequestException) { }
            await Task.Delay(100);
        }
        process.Kill();
        throw new TimeoutException("The server did not answer /health in 30 s.");

        static int FreePort()
        {
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            var free = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return free;
        }
    }

    /// <summary>The server program with the database in the folder, on a free loopback port, never port 5080.</summary>
    private static ProcessStartInfo Program(string folder, params string[] args)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = folder,
        };
        start.ArgumentList.Add(typeof(global::Program).Assembly.Location);
        foreach (var arg in args) start.ArgumentList.Add(arg);
        start.Environment["Database__Path"] = Path.Combine(folder, "test.db");
        start.Environment["Urls"] = "http://127.0.0.1:0";
        start.Environment["Logging__Console__FormatterName"] = "simple";
        return start;
    }

    private static string? Customer(string folder, int jobId)
    {
        using var connection = Open(folder);
        using var command = connection.CreateCommand();
        command.CommandText = $"select customer from job where job_id = {jobId}";
        return command.ExecuteScalar() as string;
    }

    private static int Count(string folder, string sql)
    {
        using var connection = Open(folder);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static SqliteConnection Open(string folder)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(folder, "test.db"), Pooling = false,
        }.ToString());
        connection.Open();
        return connection;
    }

    private static DateOnly ShopToday(TestHost host) => host.Services.GetRequiredService<ShopClock>().Today;
}
