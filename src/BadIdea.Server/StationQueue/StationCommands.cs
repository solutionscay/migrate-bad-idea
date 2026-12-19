using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.StationQueue;

/// <summary>
/// Start, resume, pause and complete of a station task (OP-STATION-02 to OP-STATION-04). Each command runs in
/// <see cref="CommandRunner"/>: one transaction that starts with BEGIN IMMEDIATE, so of two starts of one task at the
/// same time the second one waits and then sees the result of the first one (T-05-11).
/// A command checks the version of the task, not of the job: two stations that work on different lines of one job do
/// not refuse each other. The job row changes only when the last line completes.
/// </summary>
public class StationCommands(ShopDb db, CommandRunner runner)
{
    public Task<ChangeSet> RunAsync(string action, long taskId, TaskCommand command) =>
        runner.RunAsync($"task {taskId}", changes => ApplyAsync(action, taskId, command, changes));

    private async Task ApplyAsync(string action, long taskId, TaskCommand command, ChangeSet changes)
    {
        if (command.OperatorId is null || !await db.AppUsers.AnyAsync(u => u.Id == command.OperatorId && u.Active))
            throw Refusals.BadRequest("Select an operator first.");

        var task = await db.SubJobTasks.SingleOrDefaultAsync(t => t.Id == taskId)
            ?? throw Refusals.NotFound($"Task {taskId} does not exist.");
        Refusals.CheckVersion(command.Version, task.RowVersion, $"the {task.ProcessId} task of {task.ProductId} in job {task.JobId}");

        var job = await db.Jobs.SingleAsync(j => j.JobId == task.JobId);
        var lineTasks = await db.SubJobTasks.Where(t => t.JobId == task.JobId && t.ProductId == task.ProductId).ToListAsync();
        var open = await db.TaskTimes.SingleOrDefaultAsync(t =>
            t.JobId == task.JobId && t.ProductId == task.ProductId && t.ProcessId == task.ProcessId && t.TimeStop == null);
        if (StationRules.Check(action, job, task, StationRules.LineAt(lineTasks), open is not null) is { } refusal)
            throw refusal;

        var now = DateTime.UtcNow;
        changes.Add(ChangeScopes.Queue(task.ProcessId), task.JobId, task.Id);
        changes.Add(ChangeScopes.Jobs, task.JobId); // the Master Job Queue shows the task states

        if (action is TaskActions.Start or TaskActions.Resume)
        {
            // BR-STATION-05: the process comes from the task, never from the request. A start records the quantity.
            var line = await db.SubJobs.SingleAsync(l => l.JobId == task.JobId && l.ProductId == task.ProductId);
            db.Add(new TaskTime
            {
                JobId = task.JobId, ProductId = task.ProductId, ProcessId = task.ProcessId, TimeStart = now,
                Quantity = action == TaskActions.Start ? line.PartQuantity : null, RecordedByUserId = command.OperatorId,
            });
            await SetStatusAsync(task, TaskStates.InWork);
            await db.SaveChangesAsync();
            return;
        }

        open!.TimeStop = now; // BR-STATION-06: the one open record of the task
        if (action == TaskActions.Pause)
        {
            await SetStatusAsync(task, TaskStates.Paused);
            await db.SaveChangesAsync();
            return;
        }

        // BR-STATION-07: the next task of the line becomes Ready. BR-STATION-08: after the last task the line is complete.
        await SetStatusAsync(task, TaskStates.Completed);
        await db.SaveChangesAsync(); // first: the index permits one open task for each line
        var next = lineTasks.Where(t => t.ProcessSequence > task.ProcessSequence && t.TaskStatusId == TaskStates.Waiting)
            .MinBy(t => t.ProcessSequence);
        if (next is not null)
        {
            await SetStatusAsync(next, TaskStates.Ready);
            changes.Add(ChangeScopes.Queue(next.ProcessId), task.JobId, next.Id); // the line arrives in that station queue
        }
        else
        {
            var line = await db.SubJobs.SingleAsync(l => l.JobId == task.JobId && l.ProductId == task.ProductId);
            line.CompletedAt = now;
            await db.SaveChangesAsync();
            // BR-JOB-09 (OP-JOB-06): the job is complete when all its lines are complete.
            if (!await db.SubJobs.AnyAsync(l => l.JobId == task.JobId && l.CompletedAt == null))
                job.JobStatusId = JobStates.Completed;
        }
        await db.SaveChangesAsync();
    }

    private async Task SetStatusAsync(SubJobTask task, string status)
    {
        task.TaskStatusId = status;
        task.StatusSequence = await db.ProcessStatuses.Where(s => s.StatusId == status).Select(s => s.Sequence).SingleAsync();
    }
}
