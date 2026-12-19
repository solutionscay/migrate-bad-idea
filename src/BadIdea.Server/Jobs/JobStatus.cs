using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Jobs;

/// <summary>The guards of OP-JOB-04 and OP-JOB-05. The commands use them, and the same guards make allowed_actions.</summary>
public static class JobStatusRules
{
    /// <summary>A completed job is done, and a canceled job stays canceled (D-15: no "un-release").</summary>
    public static RefusedException? CheckCanChange(Job job) => job.JobStatusId switch
    {
        JobStates.Completed => Refusals.Conflict(ErrorCodes.InvalidJobState,
            $"Job {job.JobId} is completed. Its status cannot change, and it cannot be canceled."),
        JobStates.Canceled => Refusals.Conflict(ErrorCodes.InvalidJobState,
            $"Job {job.JobId} is canceled. A canceled job stays canceled."),
        _ => null,
    };

    /// <summary>The status actions that the job permits now.</summary>
    public static IEnumerable<string> Actions(Job job) =>
        CheckCanChange(job) is null ? [JobActions.ChangeStatus, JobActions.Cancel] : [];
}

/// <summary>
/// OP-JOB-04 (change the status by hand, BR-JOB-10) and OP-JOB-05 (cancel, BR-JOB-11). Each runs in
/// <see cref="CommandRunner"/>: one transaction that starts with BEGIN IMMEDIATE.
/// </summary>
public class JobStatusCommands(ShopDb db, CommandRunner runner)
{
    /// <summary>The status list of a screen (BR-JOB-10, D-19): the rows of order_status_transition, in the order of the FileMaker value list.</summary>
    public async Task<List<string>> ChoicesAsync(string? screen)
    {
        var name = CheckScreen(screen);
        var rows = await db.OrderStatusTransitions.Where(t => t.Screen == name && t.FromStatusId == null)
            .OrderBy(t => t.Id).Select(t => t.ToStatusId).ToListAsync();
        return rows;
    }

    public Task ChangeAsync(int jobId, StatusCommand command) => runner.RunAsync($"job {jobId}", async changes =>
    {
        var screen = CheckScreen(command.Screen);
        var job = await FindAsync(jobId);
        Refusals.CheckVersion(command.Version, job.RowVersion, $"job {jobId}");
        var status = command.Status?.Trim();
        if (string.IsNullOrEmpty(status))
            throw Invalid("status", "required", "Select a status.");
        if (JobStatusRules.CheckCanChange(job) is { } refusal) throw refusal;
        // "Completed" is in no list: only the completion of the last task sets it (BR-JOB-09).
        if (!await db.OrderStatusTransitions.AnyAsync(t => t.Screen == screen && t.ToStatusId == status
                && (t.FromStatusId == null || t.FromStatusId == job.JobStatusId)))
            throw new RefusedException(StatusCodes.Status422UnprocessableEntity, JobStatusErrorCodes.TransitionNotAllowed,
                status == JobStates.Completed
                    ? "No person can set the status \"Completed\". A job is completed when its last task is completed."
                    : $"The status \"{status}\" is not in the status list of this screen: {string.Join(", ", await ChoicesAsync(screen))}.",
                [new FieldError("status", "not_allowed")]);
        if (status == job.JobStatusId) return; // nothing to do

        var hasLines = await db.SubJobs.AnyAsync(s => s.JobId == jobId);
        if (status == JobStates.Entry && hasLines)
            throw Refusals.Conflict(ErrorCodes.InvalidJobState,
                $"Job {jobId} is in the job queue, so it cannot go back to \"Entry\". A job is released one time only.");
        // "Canceled" in a status list does the same as the Cancel button.
        if (status == JobStates.Canceled)
            await CancelCoreAsync(job, command.Reason, changes);
        else
        {
            job.JobStatusId = status;
            await db.SaveChangesAsync();
        }
        changes.Add(ChangeScopes.Jobs, jobId);
        if (hasLines) changes.Add(ChangeScopes.Laser, jobId); // the laser queue shows the job status
    });

    public Task CancelAsync(int jobId, CancelCommand command) => runner.RunAsync($"job {jobId}", async changes =>
    {
        var job = await FindAsync(jobId);
        Refusals.CheckVersion(command.Version, job.RowVersion, $"job {jobId}");
        if (JobStatusRules.CheckCanChange(job) is { } refusal) throw refusal;
        await CancelCoreAsync(job, command.Reason, changes);
        changes.Add(ChangeScopes.Jobs, jobId);
        changes.Add(ChangeScopes.Laser, jobId);
    });

    /// <summary>
    /// BR-JOB-11 with the default of the issue: nothing is deleted. A time that runs stops, the laser becomes free, a
    /// task that runs becomes Paused, and the other tasks keep their status. The queues leave out canceled jobs.
    /// </summary>
    private async Task CancelCoreAsync(Job job, string? reason, ChangeSet changes)
    {
        var text = reason?.Trim();
        if (string.IsNullOrEmpty(text))
            throw Invalid("reason", "required", $"Type why job {job.JobId} is canceled.");

        var now = DateTime.UtcNow;
        var paused = await db.ProcessStatuses.Where(s => s.StatusId == TaskStates.Paused).Select(s => s.Sequence).SingleAsync();
        foreach (var task in await db.SubJobTasks.Where(t => t.JobId == job.JobId && t.TaskStatusId == TaskStates.InWork).ToListAsync())
        {
            (task.TaskStatusId, task.StatusSequence) = (TaskStates.Paused, paused);
            changes.Add(ChangeScopes.Queue(task.ProcessId), job.JobId);
        }
        foreach (var run in await db.LaserRuns.Where(r => r.JobId == job.JobId && r.TimeStop == null).ToListAsync())
            run.TimeStop = now;
        foreach (var time in await db.TaskTimes.Where(t => t.JobId == job.JobId && t.TimeStop == null).ToListAsync())
            time.TimeStop = now;
        foreach (var laser in await db.Lasers.Where(l => l.JobInWork == job.JobId).ToListAsync())
            laser.JobInWork = null;
        job.JobStatusId = JobStates.Canceled;
        job.CancelReason = text;
        await db.SaveChangesAsync();
    }

    private async Task<Job> FindAsync(int jobId) =>
        await db.Jobs.SingleOrDefaultAsync(j => j.JobId == jobId) ?? throw Refusals.NotFound($"Job {jobId} does not exist.");

    private static string CheckScreen(string? screen) =>
        StatusScreens.All.Contains(screen) ? screen! : throw Invalid("screen", "unknown",
            $"The screen must be one of: {string.Join(", ", StatusScreens.All)}.");

    private static RefusedException Invalid(string field, string code, string detail) =>
        new(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, detail, [new FieldError(field, code)]);
}
