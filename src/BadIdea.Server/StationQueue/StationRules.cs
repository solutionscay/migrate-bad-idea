using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using BadIdea.Server.Laser;

namespace BadIdea.Server.StationQueue;

/// <summary>
/// The guards of the station commands (BR-STATION-04, BR-TIME-10). The commands use them, and the same guards make
/// allowed_actions, so the buttons in the client always agree with the server. D-14: a station can work on several
/// lines at the same time, so there is no check of the station itself.
/// </summary>
public static class StationRules
{
    /// <param name="lineAt">The process of the open task of the line, or null when the line is complete.</param>
    /// <param name="hasOpenEntry">The task has a time entry without a stop time.</param>
    public static RefusedException? Check(string action, Job job, SubJobTask task, string? lineAt, bool hasOpenEntry)
    {
        if (!Stations.All.Contains(task.ProcessId))
            return Refuse(ErrorCodes.InvalidTaskState, $"The {task.ProcessId} step is not a task of a station queue.");
        if (job.JobStatusId == JobStates.Canceled)
            return Refuse(ErrorCodes.InvalidJobState, $"Job {job.JobId} is canceled. Its tasks cannot change.");
        // The line must be at this station: its open task is this task.
        if (lineAt != task.ProcessId)
            return Refuse(ErrorCodes.InvalidTaskState, lineAt is null
                ? $"The line {task.ProductId} of job {job.JobId} is complete."
                : $"The line {task.ProductId} of job {job.JobId} is at {lineAt}, not at {task.ProcessId}.");

        return action switch
        {
            TaskActions.Start => CheckState(action, task, TaskStates.Ready)
                ?? (job.JobStatusId == JobStates.InProgress ? null : Refuse(ErrorCodes.InvalidJobState,
                    $"Job {job.JobId} cannot start at {task.ProcessId}: its status is \"{job.JobStatusId}\", not \"{JobStates.InProgress}\"."))
                ?? CheckNoOpenEntry(task, hasOpenEntry),
            TaskActions.Resume => CheckState(action, task, TaskStates.Paused) ?? CheckNoOpenEntry(task, hasOpenEntry),
            TaskActions.Pause or TaskActions.Complete => CheckState(action, task, TaskStates.InWork)
                ?? (hasOpenEntry ? null : Refuse(TaskErrorCodes.NoOpenEntry,
                    $"The {task.ProcessId} task of {task.ProductId} in job {job.JobId} has no open time entry.")),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
        };
    }

    /// <summary>The process of the open task of a line (one at most, BR-STATION-02), or null when the line is complete.</summary>
    public static string? LineAt(IEnumerable<SubJobTask> lineTasks) =>
        lineTasks.Where(t => LaserRules.OpenStates.Contains(t.TaskStatusId)).MinBy(t => t.ProcessSequence)?.ProcessId;

    private static RefusedException? CheckState(string action, SubJobTask task, string necessary) =>
        task.TaskStatusId == necessary ? null : Refuse(ErrorCodes.InvalidTaskState,
            $"You cannot {action} this task: its {task.ProcessId} status is \"{task.TaskStatusId}\", not \"{necessary}\".");

    private static RefusedException? CheckNoOpenEntry(SubJobTask task, bool hasOpenEntry) =>
        hasOpenEntry ? Refuse(ErrorCodes.OpenEntryExists, $"The {task.ProcessId} task of {task.ProductId} already has an open time entry.") : null;

    private static RefusedException Refuse(string code, string detail) => Refusals.Conflict(code, detail);
}
