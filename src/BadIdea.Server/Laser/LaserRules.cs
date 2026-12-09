using BadIdea.Contracts;
using BadIdea.Server.Data;

namespace BadIdea.Server.Laser;

/// <summary>The server refused a request. Code and Detail go to the client.</summary>
public class RefusedException(int status, string code, string detail) : Exception(detail)
{
    public int Status => status;
    public string Code => code;
    public string Detail => Message;
}

/// <summary>
/// The guards BR-LASER-02 and BR-LASER-03. The commands use them, and the same guards make allowed_actions,
/// so the buttons in the client always agree with the server.
/// </summary>
public static class LaserRules
{
    public static readonly string[] OpenStates = [TaskStates.Ready, TaskStates.InWork, TaskStates.Paused];

    /// <summary>The laser state comes from the laser tasks of the job; it has no column (BR-LASER-08).</summary>
    public static string? LaserStatus(IEnumerable<SubJobTask> tasks)
    {
        var states = tasks.Where(t => t.ProcessId == Process.Laser).Select(t => t.TaskStatusId).Distinct().ToList();
        return states.Count == 1 ? states[0] : null;
    }

    public static RefusedException? Check(string action, Job job, string? laserStatus, Data.Laser? laser) => action switch
    {
        LaserActions.Start => CheckState(action, laserStatus, TaskStates.Ready)
            ?? (job.JobStatusId == JobStates.InQueue ? null : Refuse(ErrorCodes.InvalidJobState,
                $"Job {job.JobId} cannot start: its status is \"{job.JobStatusId}\", not \"{JobStates.InQueue}\"."))
            ?? CheckLaserIsFree(job, laser),
        LaserActions.Resume => CheckState(action, laserStatus, TaskStates.Paused) ?? CheckLaserIsFree(job, laser),
        LaserActions.Pause or LaserActions.Complete => CheckState(action, laserStatus, TaskStates.InWork)
            ?? (laser?.JobInWork == job.JobId ? null : Refuse(ErrorCodes.InvalidTaskState,
                $"Laser {job.LaserId} does not run job {job.JobId}.")),
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
    };

    public static RefusedException LaserBusy(string? laserId, int? jobInWork) => Refuse(ErrorCodes.LaserBusy,
        jobInWork is null
            ? $"Laser {laserId} already runs a different job. Pause or complete that job first."
            : $"Laser {laserId} already runs job {jobInWork}. Pause or complete that job first.");

    private static RefusedException? CheckState(string action, string? actual, string necessary) =>
        actual == necessary ? null : Refuse(ErrorCodes.InvalidTaskState,
            $"You cannot {action} this job: its laser status is \"{actual ?? "unknown"}\", not \"{necessary}\".");

    private static RefusedException? CheckLaserIsFree(Job job, Data.Laser? laser) =>
        laser is null ? Refuse(ErrorCodes.LaserNotAssigned, $"Job {job.JobId} has no laser.")
        : laser.JobInWork is { } other && other != job.JobId ? LaserBusy(laser.LaserId, other)
        : null;

    private static RefusedException Refuse(string code, string detail) =>
        new(StatusCodes.Status409Conflict, code, detail);
}
