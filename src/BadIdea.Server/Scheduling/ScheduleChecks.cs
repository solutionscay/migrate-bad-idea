using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;

namespace BadIdea.Server.Scheduling;

/// <summary>
/// The guards of OP-SCHED-01 and OP-SCHED-02. The same guards make allowed_actions, so the editable fields in the
/// client always agree with the server. Completed work cannot get a new date (product decision, OD 07 OP-SCHED-02).
/// </summary>
public static class ScheduleChecks
{
    /// <summary>The laser date of a job: not for a canceled job, and not after the laser step is complete.</summary>
    public static RefusedException? CheckLaserDate(Job job, string? laserStatus) =>
        job.JobStatusId == JobStates.Canceled
            ? Refusals.Conflict(ErrorCodes.InvalidJobState, $"Job {job.JobId} is canceled. Its schedule cannot change.")
            : laserStatus == TaskStates.Completed
                ? Refusals.Conflict(ErrorCodes.InvalidTaskState, $"The laser step of job {job.JobId} is complete. It cannot get a new date or laser.")
                : null;

    /// <summary>The laser of a job: as the date, and not while the laser runs the job or the run is paused.</summary>
    public static RefusedException? CheckLaser(Job job, string? laserStatus) =>
        CheckLaserDate(job, laserStatus)
        ?? (laserStatus is TaskStates.InWork or TaskStates.Paused
            ? Refusals.Conflict(ErrorCodes.InvalidTaskState,
                $"Job {job.JobId} is {laserStatus} on {job.LaserId}. Complete the laser step there, or change only the date.")
            : null);

    public static IEnumerable<string> JobActions(Job job, string? laserStatus)
    {
        if (CheckLaserDate(job, laserStatus) is null) yield return ScheduleActions.SetLaserDate;
        if (CheckLaser(job, laserStatus) is null) yield return ScheduleActions.SetLaser;
    }

    /// <summary>The date of a station task: not for a completed task, and not for a canceled job.</summary>
    public static RefusedException? CheckTaskDate(Job job, SubJobTask task) =>
        !Stations.All.Contains(task.ProcessId)
            ? Refusals.Conflict(ErrorCodes.InvalidTaskState, $"The {task.ProcessId} step is not a task of a station.")
            : job.JobStatusId == JobStates.Canceled
                ? Refusals.Conflict(ErrorCodes.InvalidJobState, $"Job {job.JobId} is canceled. Its schedule cannot change.")
                : task.TaskStatusId == TaskStates.Completed
                    ? Refusals.Conflict(ErrorCodes.InvalidTaskState,
                        $"The {task.ProcessId} task of {task.ProductId} in job {job.JobId} is complete. It cannot get a new date.")
                    : null;

    public static IEnumerable<string> TaskActions(Job job, SubJobTask task) =>
        CheckTaskDate(job, task) is null ? [ScheduleActions.SetTaskDate] : [];
}
