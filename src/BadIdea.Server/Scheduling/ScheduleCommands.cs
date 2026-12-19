using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using BadIdea.Server.Laser;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Scheduling;

/// <summary>
/// OP-SCHED-01 and OP-SCHED-02 through <see cref="CommandRunner"/>. Each edit sends the version of the record that the
/// person saw: the job for the laser schedule, the task for a station date. The demo has no sign-in (AP-04 is #18).
/// </summary>
public class ScheduleCommands(ShopDb db, CommandRunner runner)
{
    /// <summary>PATCH /jobs/{id}/laser-schedule: the laser (BR-JOB-04: it needs a program file for the sheet) and the date.</summary>
    public Task<ChangeSet> SetLaserScheduleAsync(int jobId, LaserScheduleEdit edit) =>
        runner.RunAsync($"job {jobId}", async changes =>
        {
            var job = await db.Jobs.SingleOrDefaultAsync(j => j.JobId == jobId) ?? throw Refusals.NotFound($"Job {jobId} does not exist.");
            Refusals.CheckVersion(edit.Version, job.RowVersion, $"job {jobId}");
            var laserStatus = LaserRules.LaserStatus(await db.SubJobTasks.Where(t => t.JobId == jobId).ToListAsync());
            var laser = string.IsNullOrWhiteSpace(edit.LaserId) ? null : edit.LaserId.Trim();

            if (laser != job.LaserId)
            {
                if (ScheduleChecks.CheckLaser(job, laserStatus) is { } refusal) throw refusal;
                if (laser is not null && !await db.CutSheetFiles.AnyAsync(f => f.CutSheetId == job.CutSheetId && f.LaserId == laser))
                    throw new RefusedException(StatusCodes.Status422UnprocessableEntity, JobErrorCodes.LaserWithoutProgramFile,
                        job.CutSheetId is null
                            ? "Select a cut sheet before the laser: a laser needs a program file for the cut sheet."
                            : $"Laser {laser} has no program file for cut sheet {job.CutSheetId}. Select a laser that has one.",
                        [new FieldError("laser_id", "no_program_file")]);
            }
            if (edit.LaserScheduleDate != job.LaserScheduleDate && ScheduleChecks.CheckLaserDate(job, laserStatus) is { } dateRefusal)
                throw dateRefusal;

            (job.LaserId, job.LaserScheduleDate) = (laser, edit.LaserScheduleDate);
            await db.SaveChangesAsync();
            changes.Add(ChangeScopes.Schedule, jobId);
            changes.Add(ChangeScopes.Laser, jobId); // the laser queue shows the laser and the date
            changes.Add(ChangeScopes.Jobs, jobId);
        });

    /// <summary>PATCH /tasks/{id}/schedule: the date of a station task.</summary>
    public Task<ChangeSet> SetTaskScheduleAsync(long taskId, TaskScheduleEdit edit) =>
        runner.RunAsync($"task {taskId}", async changes =>
        {
            var task = await db.SubJobTasks.SingleOrDefaultAsync(t => t.Id == taskId) ?? throw Refusals.NotFound($"Task {taskId} does not exist.");
            Refusals.CheckVersion(edit.Version, task.RowVersion, $"the {task.ProcessId} task of {task.ProductId} in job {task.JobId}");
            var job = await db.Jobs.SingleAsync(j => j.JobId == task.JobId);
            if (ScheduleChecks.CheckTaskDate(job, task) is { } refusal) throw refusal;

            task.ScheduleDate = edit.ScheduleDate;
            await db.SaveChangesAsync();
            changes.Add(ChangeScopes.Schedule, task.JobId, task.Id);
            changes.Add(ChangeScopes.Queue(task.ProcessId), task.JobId, task.Id); // the station queue shows the date
        });
}
