using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BadIdea.Server.Tests;

/// <summary>The parts that all commands share: refusals, the version check, the transaction and the change events.</summary>
public sealed class CommandTests : IDisposable
{
    private readonly TestHost _server = new(folder: null, configure: host => host.ConfigureServices(services =>
        services.AddSingleton<IStartupFilter>(new FaultRoutes())));

    public void Dispose() => _server.Dispose();

    /// <summary>
    /// T-05-18, the part of the shared refusals: each refusal of the server, the ones of the laser commands and the
    /// translated database errors, is application/problem+json with a code and a text for the user, and has no text
    /// of the database or the program.
    /// </summary>
    [Fact]
    public async Task Each_refusal_has_a_code_and_a_text_for_the_user_and_no_text_of_the_database_or_the_program()
    {
        var results = new List<(string Fixture, HttpStatusCode Status, string Code, string Body)>();
        async Task Check(string fixture, HttpStatusCode status, string code, Task<HttpResponseMessage> request)
        {
            using var response = await request;
            results.Add((fixture, response.StatusCode, code, await response.Content.ReadAsStringAsync()));
            Assert.Equal((fixture, status), (fixture, response.StatusCode));
            Assert.Equal((fixture, ProblemMiddleware.ContentType), (fixture, response.Content.Headers.ContentType?.MediaType));
        }

        await Check("unknown job", HttpStatusCode.NotFound, ErrorCodes.NotFound, _server.Http.GetAsync("/api/v1/jobs/9999"));
        await Check("unknown file", HttpStatusCode.NotFound, ErrorCodes.NotFound, _server.Http.GetAsync("/api/v1/files/9999"));
        await Check("unknown address", HttpStatusCode.NotFound, ErrorCodes.NotFound, _server.Http.GetAsync("/api/v1/no-such-list"));
        await Check("wrong method", HttpStatusCode.MethodNotAllowed, ErrorCodes.BadRequest, _server.Http.DeleteAsync("/api/v1/jobs/1018"));
        await Check("body is not JSON", HttpStatusCode.BadRequest, ErrorCodes.BadRequest,
            _server.Http.PostAsync("/api/v1/jobs/1018/laser/start", new StringContent("{not json", Encoding.UTF8, "application/json")));
        await Check("no version", HttpStatusCode.BadRequest, ErrorCodes.BadRequest, Post(1018, "start", version: null));
        await Check("no operator", HttpStatusCode.BadRequest, ErrorCodes.BadRequest, Post(1018, "start", version: 1, operatorId: null));

        Assert.Equal(HttpStatusCode.OK, (await Post(1018, "start", 1)).StatusCode);
        await Check("old version", HttpStatusCode.Conflict, ErrorCodes.StaleVersion, Post(1018, "pause", 1));
        await Check("busy laser", HttpStatusCode.Conflict, ErrorCodes.LaserBusy, Post(1019, "start", 1));
        await Check("laser step complete", HttpStatusCode.Conflict, ErrorCodes.InvalidTaskState, Post(1006, "complete", 1));
        await Change(1020, job => job.JobStatusId = "On Hold");
        await Check("job on hold", HttpStatusCode.Conflict, ErrorCodes.InvalidJobState, Post(1020, "start", 2));
        await Change(1022, job => job.LaserId = null);
        await Check("no laser", HttpStatusCode.Conflict, ErrorCodes.LaserNotAssigned, Post(1022, "start", 2));
        await _server.WithDbAsync(db => db.LaserRuns.Where(r => r.JobId == 1018).ExecuteDeleteAsync());
        await Check("run is missing", HttpStatusCode.Conflict, ErrorCodes.NoOpenRun, Post(1018, "pause", 2));

        // Database errors in a command, through the same runner and middleware.
        await Check("same key twice", HttpStatusCode.Conflict, ErrorCodes.DuplicateKey, _server.Http.PostAsync("/test/duplicate", null));
        await Check("unknown reference", HttpStatusCode.Conflict, ErrorCodes.InUse, _server.Http.PostAsync("/test/reference", null));
        await Check("priority 4", HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, _server.Http.PostAsync("/test/priority", null));
        await Check("missing value", HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, _server.Http.PostAsync("/test/not-null", null));
        await Check("second open entry", HttpStatusCode.Conflict, ErrorCodes.OpenEntryExists, _server.Http.PostAsync("/test/open-entry", null));
        await Check("changed meanwhile", HttpStatusCode.Conflict, ErrorCodes.StaleVersion, _server.Http.PostAsync("/test/concurrency", null));
        await Check("program error", HttpStatusCode.InternalServerError, ErrorCodes.ServerError, _server.Http.PostAsync("/test/error", null));

        string[] forbidden = ["SQLite", "sqlite", "constraint", "Exception", "exception", "   at ", "System.", "Microsoft.",
            "SELECT", "UNIQUE", "FOREIGN", "CHECK", "NOT NULL", "job_priority_ck", "laser_task_times", "task_times.", "secret"];
        foreach (var (fixture, status, code, body) in results)
        {
            var problem = JsonSerializer.Deserialize<ApiProblem<JsonElement>>(body, ApiJson.Options)!;
            Assert.Equal((fixture, code, (int)status), (fixture, problem.Code, problem.Status));
            Assert.Equal($"urn:badidea:problem:{code}", problem.Type);
            Assert.False(string.IsNullOrWhiteSpace(problem.Title), fixture);
            Assert.False(string.IsNullOrWhiteSpace(problem.Detail), fixture);
            Assert.EndsWith(".", problem.Detail); // a sentence for the user
            var userText = problem.Title + " " + problem.Detail + " " + string.Join(" ", problem.Errors?.Select(e => e.Field + e.Code) ?? []);
            foreach (var word in forbidden)
            {
                Assert.False(userText.Contains(word), $"{fixture}: \"{word}\" in \"{userText}\"");
                if (word is "SQLite" or "Exception" or "   at " or "secret" or "constraint")
                    Assert.False(body.Contains(word), $"{fixture}: \"{word}\" in the body");
            }
        }
        Assert.Equal("priority", Assert.Single(JsonSerializer.Deserialize<ApiProblem<JsonElement>>(
            results.Single(r => r.Fixture == "priority 4").Body, ApiJson.Options)!.Errors!).Field);

        // Each code that the server knows was produced by at least one fixture.
        var codes = typeof(ErrorCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (string)f.GetValue(null)!);
        Assert.Equal(codes.Order(), results.Select(r => r.Code).Distinct().Order());
    }

    [Fact]
    public async Task A_command_takes_the_write_lock_with_its_first_statement()
    {
        await _server.Http.GetAsync("/health");
        using var scope = _server.Services.CreateScope();
        var runner = scope.ServiceProvider.GetRequiredService<CommandRunner>();
        var inside = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        // The command reads and writes nothing. With BEGIN DEFERRED it would not hold a lock yet.
        var command = runner.RunAsync("test", async _ => { inside.SetResult(); await release.Task; });
        await inside.Task;

        await using var other = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _server.DatabasePath, DefaultTimeout = 1 }.ToString());
        await other.OpenAsync();
        await using (var begin = other.CreateCommand())
        {
            begin.CommandText = "BEGIN IMMEDIATE";
            var busy = await Assert.ThrowsAsync<SqliteException>(() => begin.ExecuteNonQueryAsync());
            Assert.Equal(5, busy.SqliteErrorCode); // SQLITE_BUSY
        }

        release.SetResult();
        await command;
        await using var after = other.CreateCommand();
        after.CommandText = "BEGIN IMMEDIATE; ROLLBACK;";
        await after.ExecuteNonQueryAsync(); // free again after the commit
    }

    [Fact]
    public async Task After_each_saved_command_one_event_for_each_changed_list_and_none_after_a_refusal()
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

        Assert.Equal(HttpStatusCode.OK, (await Post(1018, "start", 1)).StatusCode);
        await WaitFor(() => events.Count >= 2);
        Assert.Equal([new QueueChanged(ChangeScopes.Laser, 1018), new QueueChanged(ChangeScopes.Jobs, 1018)], events.ToArray());

        events.Clear();
        Assert.Equal(HttpStatusCode.Conflict, (await Post(1019, "start", 1)).StatusCode); // laser busy: nothing saved
        Assert.Equal(HttpStatusCode.OK, (await Post(1018, "complete", 2)).StatusCode);
        await WaitFor(() => events.Count >= 3);
        await Task.Delay(300);
        // The lines of job 1018 go to the brake next (one line has no step after the laser).
        Assert.Equal(["brake", "jobs", "laser"], events.Select(e => e.Scope).Order());
        Assert.All(events, e => Assert.Equal((1018, null), (e.JobId, e.TaskId)));
    }

    private Task<HttpResponseMessage> Post(int jobId, string action, int? version, long? operatorId = 1) =>
        _server.Http.PostAsJsonAsync($"/api/v1/jobs/{jobId}/laser/{action}", new LaserCommand(version, operatorId), ApiJson.Options);

    private Task Change(int jobId, Action<Job> change) => _server.WithDbAsync(async db =>
    {
        change(await db.Jobs.SingleAsync(j => j.JobId == jobId));
        await db.SaveChangesAsync();
    });

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) await Task.Delay(50);
        Assert.True(condition());
    }

    /// <summary>Commands that fail in the database or in the program, run through the shared runner and middleware.</summary>
    private sealed class FaultRoutes : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseRouting();
            app.UseEndpoints(endpoints =>
            {
                Map("/test/duplicate", db => db.Add(new Data.Laser { LaserId = "Ventis 1" }));
                Map("/test/reference", db => db.Add(new Job { JobId = 5000, ProductId = "NO SUCH PRODUCT" }));
                Map("/test/priority", db => db.Jobs.First().Priority = 4);
                Map("/test/not-null", db => db.Add(new OrderStatusTransition { Screen = null!, ToStatusId = "Entry" }));
                Map("/test/open-entry", db =>
                {
                    var task = db.SubJobTasks.First(t => t.ProcessId == "Brake");
                    for (var i = 0; i < 2; i++)
                        db.Add(new TaskTime { JobId = task.JobId, ProductId = task.ProductId, ProcessId = task.ProcessId, TimeStart = DateTime.UtcNow });
                });
                Map("/test/concurrency", db =>
                {
                    var job = db.Jobs.First();
                    db.Database.ExecuteSql($"UPDATE job SET row_version = row_version + 1 WHERE id = {job.Id}");
                    job.Description = "changed";
                });
                Map("/test/error", _ => throw new InvalidOperationException("secret: SELECT * FROM job failed in System.Data"));

                void Map(string path, Action<ShopDb> change) => endpoints.MapPost(path, async (CommandRunner runner, ShopDb db) =>
                {
                    await runner.RunAsync("this record", async _ =>
                    {
                        change(db);
                        await db.SaveChangesAsync();
                    });
                    return Results.Ok();
                });
            });
        };
    }
}
