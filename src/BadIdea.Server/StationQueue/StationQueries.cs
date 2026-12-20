using BadIdea.Contracts;
using BadIdea.Server.Data;
using BadIdea.Server.Laser;
using BadIdea.Server.Scheduling;
using BadIdea.Server.Times;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.StationQueue;

/// <summary>Reads for the station queue screens (OP-STATION-01, UI-08).</summary>
public class StationQueries(ShopDb db, TimeQueries times)
{
    /// <summary>
    /// BR-STATION-01: the lines whose open task is a task of this station. With showCompleted: the completed tasks of
    /// this station. BR-STATION-03: the filters use the process of the screen. Canceled jobs leave all queues.
    /// </summary>
    public async Task<List<StationQueueRow>> QueueAsync(string station, string? status, string? q, string? product, bool showCompleted)
    {
        var tasks = db.SubJobTasks.AsNoTracking().Where(t => t.ProcessId == station);
        tasks = showCompleted
            ? tasks.Where(t => t.TaskStatusId == TaskStates.Completed)
            : tasks.Where(t => LaserRules.OpenStates.Contains(t.TaskStatusId)); // one open task for each line (BR-STATION-02)

        var rows =
            from task in tasks
            join job in db.Jobs on task.JobId equals job.JobId
            join part in db.Products on task.ProductId equals part.ProductId
            where job.JobStatusId != JobStates.Canceled
            select new { task, job, part };
        if (!string.IsNullOrWhiteSpace(status)) rows = rows.Where(r => r.job.JobStatusId == status);
        if (!string.IsNullOrWhiteSpace(q)) rows = rows.Where(r => r.job.JobId.ToString().Contains(q.Trim()));
        if (!string.IsNullOrWhiteSpace(product))
        {
            var text = product.Trim().ToLower();
            rows = rows.Where(r => r.task.ProductId.ToLower().Contains(text));
        }

        return await rows
            .OrderBy(r => r.job.Priority).ThenBy(r => r.job.DueDate).ThenBy(r => r.job.JobId).ThenBy(r => r.task.ProductId)
            .Select(r => new StationQueueRow(r.task.Id, r.job.JobId, r.task.ProductId, r.part.Description, r.job.Priority,
                r.task.ProcessId, r.task.TaskStatusId, r.job.JobStatusId, r.task.ScheduleDate, r.job.DueDate))
            .ToListAsync();
    }

    public async Task<StationTask?> TaskAsync(long taskId)
    {
        var task = await db.SubJobTasks.AsNoTracking().SingleOrDefaultAsync(t => t.Id == taskId);
        if (task is null) return null;
        var job = await db.Jobs.AsNoTracking().SingleAsync(j => j.JobId == task.JobId);
        var line = await db.SubJobs.AsNoTracking().SingleAsync(l => l.JobId == task.JobId && l.ProductId == task.ProductId);
        var part = await db.Products.AsNoTracking().SingleAsync(p => p.ProductId == task.ProductId);
        var jobTasks = await db.SubJobTasks.AsNoTracking().Where(t => t.JobId == task.JobId).ToListAsync();
        var lineAt = StationRules.LineAt(jobTasks.Where(t => t.ProductId == task.ProductId));

        var entries = await TimesAsync(task);
        var hasOpenEntry = entries.Any(t => t.TimeStop is null);
        var actions = TaskActions.All.Where(a => StationRules.Check(a, job, task, lineAt, hasOpenEntry) is null)
            .Concat(TimeRules.TaskActions(task)).Concat(ScheduleChecks.TaskActions(job, task)).ToList();
        var average = await times.AverageAsync(task.ProductId, task.ProcessId);

        // Items on Order with the process where each line is (UI-08), or "Completed".
        var lines = await (
            from l in db.SubJobs
            join p in db.Products on l.ProductId equals p.ProductId
            where l.JobId == task.JobId
            orderby l.ProductId
            select new { l.PartQuantity, l.ProductId, p.Description, l.CompletedAt }).ToListAsync();
        var stationLines = lines.Select(l => new StationLine(l.PartQuantity, l.ProductId, l.Description,
            l.CompletedAt is not null ? TaskStates.Completed
            : StationRules.LineAt(jobTasks.Where(t => t.ProductId == l.ProductId)) ?? TaskStates.Waiting)).ToList();

        return new StationTask(task.Id, task.RowVersion, task.JobId, task.ProductId, part.Description, task.ProcessId,
            task.TaskStatusId, line.PartQuantity, task.ScheduleDate,
            entries.Sum(t => t.ElapsedSeconds ?? 0), lineAt, entries, stationLines, await PanelAsync(task.ProcessId, part), actions,
            average, TimeQueries.Estimate(average, task.ProcessId, line.PartQuantity));
    }

    /// <summary>BR-TIME-05: the time of a record is stop - start. An open record has no time yet.</summary>
    private async Task<List<TaskTimeEntry>> TimesAsync(SubJobTask task)
    {
        var rows = await (
            from time in db.TaskTimes
            join user in db.AppUsers on time.RecordedByUserId equals user.Id into users
            from user in users.DefaultIfEmpty()
            where time.JobId == task.JobId && time.ProductId == task.ProductId && time.ProcessId == task.ProcessId
            orderby time.TimeStart
            select new { time.Id, time.TimeStart, time.TimeStop, time.Quantity, time.RowVersion, Name = user == null ? null : user.DisplayName }).ToListAsync();
        return rows.Select(r => new TaskTimeEntry(r.Id, r.TimeStart, r.TimeStop, (r.TimeStop - r.TimeStart)?.TotalSeconds, r.Quantity, r.Name,
            r.RowVersion)).ToList();
    }

    /// <summary>The station panel of UI-08 for the part of the line.</summary>
    private async Task<StationPanel> PanelAsync(string station, Product part)
    {
        switch (station)
        {
            case Stations.Brake:
            {
                var profile = await db.BrakeProfiles.AsNoTracking().SingleOrDefaultAsync(b => b.BrakeProfileId == part.BrakeProfileId);
                var steps = await db.BrakeContainers.AsNoTracking()
                    .Where(c => c.BrakeProfileId == part.BrakeProfileId && c.BrakeContainerFileId != null)
                    .OrderBy(c => c.Step).ThenBy(c => c.Id).ToListAsync();
                return new StationPanel(part.BrakeProfileId, profile?.Description, null, [],
                    steps.Select(s => new StationImage(s.BrakeContainerFileId!.Value,
                        s.Step is { } step ? $"Step {step}: {s.Description}" : s.Description)).ToList());
            }
            case Stations.Weld:
            {
                var profiles = await (
                    from link in db.WeldProfilesForProducts
                    join profile in db.WeldProfiles on link.WeldProfileId equals profile.WeldProfileId
                    where link.ProductId == part.ProductId
                    orderby link.Sequence, link.WeldProfileId
                    select new { link.Sequence, profile.WeldProfileId, profile.Description }).ToListAsync();
                var ids = profiles.Select(p => p.WeldProfileId).ToList();
                var images = (await db.WeldContainers.AsNoTracking()
                    .Where(c => ids.Contains(c.WeldProfileId!) && c.ImageFileId != null).OrderBy(c => c.Id).ToListAsync())
                    .ToLookup(c => c.WeldProfileId);
                var specs = (await db.WeldProfileSpecs.AsNoTracking()
                    .Where(s => ids.Contains(s.WeldProfileId!)).OrderBy(s => s.WelderId).ThenBy(s => s.Id).ToListAsync())
                    .ToLookup(s => s.WeldProfileId);
                return new StationPanel(null, null, null, profiles.Select(p => new StationItem(p.Sequence, p.WeldProfileId, p.Description, null,
                    images[p.WeldProfileId].Select(c => new StationImage(c.ImageFileId!.Value, null)).ToList(),
                    specs[p.WeldProfileId].Select(s => new StationWeldSpec(s.WelderId, s.Amperage, s.Wire, s.Gas)).ToList())).ToList(), []);
            }
            case Stations.Blast:
            {
                var profile = await db.BlastProfiles.AsNoTracking().SingleOrDefaultAsync(b => b.BlastProfileId == part.BlastProfileId);
                return new StationPanel(part.BlastProfileId, profile?.Description, null, [], []);
            }
            case Stations.Tap:
            {
                var toolings = await (
                    from link in db.TapToolingProfiles
                    join tooling in db.TapToolingDetails on link.TapToolingId equals tooling.TapToolingId
                    where link.ProductId == part.ProductId
                    orderby link.Sequence, link.TapToolingId
                    select new { link.Sequence, tooling.TapToolingId, tooling.Description, tooling.Notes }).ToListAsync();
                var ids = toolings.Select(t => t.TapToolingId).ToList();
                var images = (await db.TapToolingContainers.AsNoTracking()
                    .Where(c => ids.Contains(c.TapToolingId!) && c.ImageFileId != null).OrderBy(c => c.Id).ToListAsync())
                    .ToLookup(c => c.TapToolingId);
                return new StationPanel(null, null, null, toolings.Select(t => new StationItem(t.Sequence, t.TapToolingId, t.Description, t.Notes,
                    images[t.TapToolingId].Select(c => new StationImage(c.ImageFileId!.Value, null)).ToList(), [])).ToList(), []);
            }
            default: // Finishing
            {
                var images = await db.FinishingContainers.AsNoTracking()
                    .Where(c => c.ProductId == part.ProductId && c.ContainerFileId != null).OrderBy(c => c.Id)
                    .Select(c => c.ContainerFileId!.Value).ToListAsync();
                return new StationPanel(null, null, part.FinishingNotes, [], images.Select(id => new StationImage(id, null)).ToList());
            }
        }
    }
}
