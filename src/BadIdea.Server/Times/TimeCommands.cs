using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using BadIdea.Server.Laser;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Times;

/// <summary>
/// OP-TIME-01: the corrections of a time record (BR-TIME-11) through <see cref="CommandRunner"/>. Each edit sends the
/// version of the record; an old version gives 409 stale_version. A correction changes the actual time, the average
/// and the estimates, so the change event goes to the queue of the process: each client of that queue reads it again.
/// The demo has no sign-in: each person can edit each record (AP-06 is #18). The audit row is #20.
/// </summary>
public class TimeCommands(ShopDb db, CommandRunner runner)
{
    /// <summary>PATCH /time-entries/{id}: a time entry of a station task (start, stop, quantity).</summary>
    public Task<ChangeSet> EditTaskTimeAsync(long id, TimeEntryEdit edit) =>
        runner.RunAsync($"time entry {id}", async changes =>
        {
            var entry = await db.TaskTimes.SingleOrDefaultAsync(t => t.Id == id)
                ?? throw Refusals.NotFound($"Time entry {id} does not exist.");
            Refusals.CheckVersion(edit.Version, entry.RowVersion, $"the {entry.ProcessId} time of {entry.ProductId} in job {entry.JobId}");
            var task = await db.SubJobTasks.SingleAsync(t => t.JobId == entry.JobId && t.ProductId == entry.ProductId && t.ProcessId == entry.ProcessId);
            if (!TimeRules.TaskActions(task).Contains(TimeActions.EditTimes))
                throw Refusals.Conflict(ErrorCodes.InvalidTaskState, $"The {task.ProcessId} times cannot be edited here.");
            var values = edit with { TimeStart = TimeRules.Utc(edit.TimeStart), TimeStop = TimeRules.Utc(edit.TimeStop) };
            if (TimeRules.CheckValues(values, entry.TimeStop is null, hasQuantity: true, DateTime.UtcNow) is { } refusal) throw refusal;

            entry.TimeStart = values.TimeStart!.Value;
            entry.TimeStop = values.TimeStop;
            entry.Quantity = values.Quantity;
            await db.SaveChangesAsync();
            changes.Add(ChangeScopes.Queue(entry.ProcessId), entry.JobId, task.Id);
        });

    /// <summary>PATCH /laser-runs/{id}: a laser run (start, stop), after the laser step of its job is complete.</summary>
    public Task<ChangeSet> EditLaserRunAsync(long id, TimeEntryEdit edit) =>
        runner.RunAsync($"laser run {id}", async changes =>
        {
            var run = await db.LaserRuns.SingleOrDefaultAsync(r => r.Id == id)
                ?? throw Refusals.NotFound($"Laser run {id} does not exist.");
            Refusals.CheckVersion(edit.Version, run.RowVersion, $"the laser time of job {run.JobId}");
            var tasks = await db.SubJobTasks.Where(t => t.JobId == run.JobId).ToListAsync();
            if (!TimeRules.LaserActions(LaserRules.LaserStatus(tasks)).Contains(TimeActions.EditTimes))
                throw Refusals.Conflict(ErrorCodes.InvalidTaskState,
                    $"The laser times of job {run.JobId} can be edited after the laser step is complete.");
            var values = edit with { TimeStart = TimeRules.Utc(edit.TimeStart), TimeStop = TimeRules.Utc(edit.TimeStop) };
            if (TimeRules.CheckValues(values, run.TimeStop is null, hasQuantity: false, DateTime.UtcNow) is { } refusal) throw refusal;

            run.TimeStart = values.TimeStart!.Value;
            run.TimeStop = values.TimeStop;
            await db.SaveChangesAsync();
            // The laser average is per cut sheet and file (BR-TIME-03): the laser queue reads all its jobs again.
            changes.Add(ChangeScopes.Laser, run.JobId);
        });
}
