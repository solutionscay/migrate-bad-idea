using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Laser;

/// <summary>
/// Start, resume, pause and complete (OP-LASER-02 to OP-LASER-04). Each command runs in <see cref="CommandRunner"/>:
/// one transaction that starts with BEGIN IMMEDIATE, so when two requests arrive together, the second one waits and
/// then sees the result of the first one.
/// </summary>
public class LaserCommands(ShopDb db, CommandRunner runner)
{
    public Task<ChangeSet> RunAsync(string action, int jobId, LaserCommand command) =>
        runner.RunAsync($"job {jobId}", changes => ApplyAsync(action, jobId, command, changes));

    private async Task ApplyAsync(string action, int jobId, LaserCommand command, ChangeSet changes)
    {
        if (command.OperatorId is null || !await db.AppUsers.AnyAsync(u => u.Id == command.OperatorId && u.Active))
            throw Refusals.BadRequest("Select an operator first.");

        var job = await db.Jobs.SingleOrDefaultAsync(j => j.JobId == jobId)
            ?? throw Refusals.NotFound($"Job {jobId} does not exist.");
        // The job version is required here (the plan makes it optional): it covers the tasks and runs of the job too.
        Refusals.CheckVersion(command.Version, job.RowVersion, $"job {jobId}");

        var laser = await db.Lasers.SingleOrDefaultAsync(l => l.LaserId == job.LaserId);
        var tasks = await db.SubJobTasks.Where(t => t.JobId == jobId).ToListAsync();
        if (LaserRules.Check(action, job, LaserRules.LaserStatus(tasks), laser) is { } refusal)
            throw refusal;

        var now = DateTime.UtcNow;
        var laserTasks = tasks.Where(t => t.ProcessId == Process.Laser).ToList();
        // The job version covers its tasks and runs too, so each command must change it (also pause, which changes no job field).
        db.Entry(job).State = EntityState.Modified;
        changes.Add(ChangeScopes.Laser, jobId);
        changes.Add(ChangeScopes.Jobs, jobId); // the job status and the laser state show on the job lists

        if (action is LaserActions.Start or LaserActions.Resume)
        {
            job.JobStatusId = JobStates.InProgress; // BR-JOB-08
            laser!.JobInWork = jobId;
            await SetStatusAsync(laserTasks, TaskStates.InWork);
            db.Add(new LaserRunRow
            {
                JobId = jobId,
                TimeStart = now,
                RecordedByUserId = command.OperatorId,
                LaserId = job.LaserId,
                CutSheetId = job.CutSheetId,
                CutSheetFileId = await db.CutSheetFiles
                    .Where(f => f.CutSheetId == job.CutSheetId && f.LaserId == job.LaserId)
                    .Select(f => f.CutSheetFileId).SingleOrDefaultAsync(),
            });
            await db.SaveChangesAsync();
            return;
        }

        var run = await db.LaserRuns.SingleOrDefaultAsync(r => r.JobId == jobId && r.TimeStop == null)
            ?? throw Refusals.Conflict(ErrorCodes.NoOpenRun, $"Job {jobId} has no open laser run.");
        run.TimeStop = now;
        laser!.JobInWork = null;

        if (action == LaserActions.Pause)
        {
            await SetStatusAsync(laserTasks, TaskStates.Paused);
            await db.SaveChangesAsync();
            return;
        }

        await SetStatusAsync(laserTasks, TaskStates.Completed);
        await MoveLinesToNextTaskAsync(job, tasks, now, changes);
        await db.SaveChangesAsync();
    }

    /// <summary>BR-LASER-06: the next task of each line becomes Ready. BR-JOB-09: a job with no task left is complete.</summary>
    private async Task MoveLinesToNextTaskAsync(Job job, List<SubJobTask> tasks, DateTime now, ChangeSet changes)
    {
        // Save the completed laser tasks first: the index permits only one open task for each line.
        await db.SaveChangesAsync();

        var lines = await db.SubJobs.Where(s => s.JobId == job.JobId).ToListAsync();
        foreach (var line in lines)
        {
            var next = tasks
                .Where(t => t.ProductId == line.ProductId && t.TaskStatusId != TaskStates.Completed)
                .MinBy(t => t.ProcessSequence);
            if (next is null)
                line.CompletedAt ??= now;
            else if (next.TaskStatusId == TaskStates.Waiting)
            {
                await SetStatusAsync([next], TaskStates.Ready);
                changes.Add(ChangeScopes.Queue(next.ProcessId), job.JobId); // the line arrives in that station queue
            }
        }
        if (tasks.All(t => t.TaskStatusId == TaskStates.Completed))
            job.JobStatusId = JobStates.Completed;
    }

    private async Task SetStatusAsync(List<SubJobTask> tasks, string status)
    {
        var sequence = await db.ProcessStatuses.Where(s => s.StatusId == status).Select(s => s.Sequence).SingleAsync();
        foreach (var task in tasks)
        {
            task.TaskStatusId = status;
            task.StatusSequence = sequence;
        }
    }
}
