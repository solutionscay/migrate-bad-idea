using System.Net.Http.Json;
using BadIdea.Contracts;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Tests;

/// <summary>
/// The demo delivery (#13): the work that each screen has after the first start.
/// </summary>
public class DeliveryTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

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
}
