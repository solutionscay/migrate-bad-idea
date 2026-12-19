using BadIdea.Contracts;

namespace BadIdea.Client.Tests;

/// <summary>Two clients on one server: the change event of a command updates the other client without a click.</summary>
public class TwoClientTests
{
    [Fact]
    public Task A_job_that_one_client_starts_and_pauses_changes_in_the_other_client() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (windowA, modelA, laserA) = await UiSession.OpenAsync(server);
        var (windowB, _, laserB) = await UiSession.OpenAsync(server);

        var job = laserA.Job!.JobId;
        Assert.Equal(job, laserB.Job?.JobId); // both show the first job of the queue
        Assert.Equal(TaskStates.Ready, laserB.Job!.LaserStatus);

        modelA.SelectedOperator = modelA.Operators.First();
        await laserA.StartCommand.ExecuteAsync(null);
        Assert.False(laserA.IsMessageRefusal, laserA.Message);
        await UiSession.WaitForAsync(() => laserB.Job?.LaserStatus == TaskStates.InWork
            && laserB.Queue.Items.Single(r => r.JobId == job).LaserStatus == TaskStates.InWork, "client B shows the job in work");
        Assert.Contains(LaserActions.Pause, laserB.Job!.AllowedActions);

        await laserA.PauseCommand.ExecuteAsync(null);
        await UiSession.WaitForAsync(() => laserB.Job?.LaserStatus == TaskStates.Paused
            && laserB.Queue.Items.Single(r => r.JobId == job).LaserStatus == TaskStates.Paused, "client B shows the job paused");
        Assert.Single(laserB.Job!.LaserRuns);
        windowA.Close();
        windowB.Close();
    });
}
