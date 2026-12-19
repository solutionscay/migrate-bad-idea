using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using BadIdea.Client.Pages;
using BadIdea.Contracts;

namespace BadIdea.Client.Tests;

/// <summary>
/// The open parts of the Laser Queue (UI-07): the header edits Status, Due Date, Priority and Shipping; Start Date and
/// the cut sheet notes; the buttons of each laser status (T-06-04); and the smallest window with a message, the busy
/// note or a question (#16). Demo jobs 1018, 1019, 1021 and 1023 use Ventis 2; 1020 and 1022 use Ventis 1.
/// </summary>
public class LaserQueueEditTests
{
    /// <summary>
    /// The flow of the issue: client A starts job 1018, and client B shows In Work without a click. A start of job 1019
    /// on the same laser is refused with the reason. Client A changes the priority, the shipping and the due date of
    /// job 1019, and both clients show them; the selection of B stays.
    /// </summary>
    [Fact]
    public Task A_start_and_the_header_edits_of_one_client_show_in_the_other() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (windowA, modelA, laserA) = await OpenAsync(server);
        var (windowB, modelB, laserB) = await OpenAsync(server);
        modelA.SelectedOperator = modelA.Operators.First();
        modelB.SelectedOperator = modelB.Operators.Skip(1).First();
        await SelectAsync(laserA, 1018);
        await SelectAsync(laserB, 1018);

        await laserA.StartCommand.ExecuteAsync(null);
        await UiSession.WaitForAsync(() => laserB.Job?.LaserStatus == TaskStates.InWork
            && laserB.Queue.Items.Single(r => r.JobId == 1018).LaserStatus == TaskStates.InWork, "B shows 1018 In Work");
        Assert.Equal(JobStates.InProgress, Combo(windowB, "Job status").SelectedItem); // shown, though not a choice of the screen

        await SelectAsync(laserB, 1019);
        await laserB.StartCommand.ExecuteAsync(null);
        Assert.True(laserB.IsMessageRefusal);
        Assert.Equal("Laser Ventis 2 already runs job 1018. Pause or complete that job first.", laserB.Message);
        Assert.Equal(TaskStates.Ready, laserB.Job!.LaserStatus);

        // A changes the header of 1019 through the screen; B shows each value without a click.
        await SelectAsync(laserA, 1019);
        var job = laserA.Job!;
        Assert.Equal(Format.DateText(job.StartDate), Field(windowA, "Start Date"));
        var shipping = laserA.Header.ShippingChoices.First(s => s != job.ShippingId);
        Combo(windowA, "Priority").SelectedItem = 1;
        await UiSession.WaitForAsync(() => laserA.Job?.Priority == 1 && laserA.Header.Message == "Job 1019 is saved.", "the priority in A");
        Combo(windowA, "Shipping").SelectedItem = shipping;
        await UiSession.WaitForAsync(() => laserA.Job?.ShippingId == shipping, "the shipping in A");
        var due = new DateOnly(2027, 2, 3);
        Box(windowA, "Due date").Text = Format.DateText(due);
        await laserA.Header.SaveAsync(); // Enter or leaving the box: two windows in one test share the keyboard focus
        Assert.Equal((1, shipping, due), (laserA.Job!.Priority, laserA.Job.ShippingId, laserA.Job.DueDate));
        Assert.False(laserA.Header.IsMessageRefusal);

        await UiSession.WaitForAsync(() => laserB.Job is { Priority: 1 } b && b.ShippingId == shipping && b.DueDate == due
            && laserB.Queue.Items.Single(r => r.JobId == 1019) is { Priority: 1 } row && row.DueDate == due, "B shows the new header");
        UiSession.Settle(windowB);
        Assert.Equal((1, shipping, Format.DateText(due)), (Combo(windowB, "Priority").SelectedItem, Combo(windowB, "Shipping").SelectedItem, Box(windowB, "Due date").Text));
        Assert.Equal(1019, laserB.Queue.Selected?.JobId);
        windowA.Close();
        windowB.Close();
    });

    /// <summary>The gate of the edits: an old version gives a conflict message; the typed due date stays, and a second save works.</summary>
    [Fact]
    public Task An_old_version_gives_a_conflict_message_and_keeps_the_typed_due_date() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, laser) = await OpenAsync(server);
        await SelectAsync(laser, 1020);
        var typed = Format.DateText(new DateOnly(2027, 3, 4));
        Box(window, "Due date").Text = typed;
        await StaleChangeAsync(server, 1020); // a change without an event: the shown version is old

        await laser.Header.SaveAsync();
        Assert.True(laser.Header.IsMessageRefusal);
        Assert.StartsWith("A different client changed job 1020.", laser.Header.Message);
        await UiSession.WaitForAsync(() => laser.Job?.Description == "Changed meanwhile", "the job as it is now");
        UiSession.Settle(window);
        Assert.Equal(typed, Box(window, "Due date").Text);
        Assert.Equal("Changed meanwhile", Field(window, "Description"));
        Assert.True(MessageInJobDetail(window).IsEffectivelyVisible);

        await laser.Header.SaveAsync(); // with the version of now
        Assert.Equal("Job 1020 is saved.", laser.Header.Message);
        Assert.Equal(new DateOnly(2027, 3, 4), laser.Job!.DueDate);
        Assert.Equal("Changed meanwhile", laser.Job.Description); // the other fields went with the values of now

        // A date that is not a date is not sent.
        Box(window, "Due date").Text = "next week";
        await laser.Header.SaveAsync();
        Assert.True(laser.Header.IsMessageRefusal);
        Assert.StartsWith("The due date must be a date", laser.Header.Message);
        Assert.Equal(new DateOnly(2027, 3, 4), laser.Job!.DueDate);
        window.Close();
    });

    /// <summary>
    /// The status list of the laser screen has Canceled, In Queue, In Progress, On Hold and Pending, and not "Completed".
    /// A status saves at once. "Canceled" asks for a reason; the job then leaves the queue. A job whose laser step is
    /// complete and that is complete keeps its header. The notes of the cut sheet show.
    /// </summary>
    [Fact]
    public Task The_status_list_has_the_statuses_of_the_laser_screen_and_Canceled_asks_first() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        await SetNotesAsync(server, "HR11GA-48X120-BRENT3", "Use the thin nozzle.");
        var (window, model, laser) = await OpenAsync(server);
        model.SelectedOperator = model.Operators.First();
        await SelectAsync(laser, 1018);
        var status = Combo(window, "Job status");
        Assert.Equal([JobStates.Canceled, JobStates.InQueue, JobStates.InProgress, JobStates.OnHold, JobStates.Pending], status.Items.Cast<string>());
        Assert.Equal("Use the thin nozzle.", Text(window, "Cut sheet notes"));

        status.SelectedItem = JobStates.OnHold;
        await UiSession.WaitForAsync(() => laser.Job?.JobStatusId == JobStates.OnHold
            && laser.Queue.Items.Single(r => r.JobId == 1018).JobStatusId == JobStates.OnHold, "On Hold");
        Assert.Equal("Job 1018 is now \"On Hold\".", laser.Header.Message);
        Assert.False(laser.CanStart); // Start needs In Queue
        status.SelectedItem = JobStates.InQueue;
        await UiSession.WaitForAsync(() => laser.Job?.JobStatusId == JobStates.InQueue && laser.CanStart, "In Queue again");

        // Canceled: the question in Job Detail (this screen has no Cancel Job button), then the job leaves the queue.
        UiSession.Settle(window);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), b => b.Content as string == "Cancel Job" && b.IsEffectivelyVisible);
        status.SelectedItem = JobStates.Canceled;
        UiSession.Settle(window);
        Assert.True(laser.Header.Status.IsAskingCancel);
        Box(window, "Cancel reason").Text = "The customer canceled the order.";
        UiSession.Settle(window);
        UiSession.Click(window, VisibleButton(window, "Yes, cancel the job"));
        await UiSession.WaitForAsync(() => laser.Queue.Items.All(r => r.JobId != 1018) && laser.Job?.JobStatusId == JobStates.Canceled, "1018 leaves the queue");
        // The panels still show the job that left the list (as after Complete), with the result; it cannot change any more.
        Assert.Equal("Job 1018 is canceled.", laser.Header.Message);
        UiSession.Settle(window);
        Assert.False(Combo(window, "Job status").IsEffectivelyEnabled);
        Assert.False(Box(window, "Due date").IsEffectivelyEnabled);
        Assert.False(laser.CanStart);

        // A job that the laser completes and that has no step after the laser: Completed, its header is read-only.
        await SelectAsync(laser, 1022);
        await laser.StartCommand.ExecuteAsync(null);
        await laser.CompleteCommand.ExecuteAsync(null);
        laser.ShowCompleted = true;
        await UiSession.WaitForAsync(() => laser.Queue.Items.Any(r => r.JobId == 1022), "1022 with Task Complete");
        await SelectAsync(laser, 1022);
        UiSession.Settle(window);
        Assert.Equal(TaskStates.Completed, laser.Job!.LaserStatus);
        Assert.Equal(laser.Job.JobStatusId != JobStates.Completed, Combo(window, "Job status").IsEffectivelyEnabled);
        Assert.Equal(laser.Job.JobStatusId != JobStates.Completed, Combo(window, "Priority").IsEffectivelyEnabled);
        window.Close();
    });

    /// <summary>T-06-04: each laser status shows its own buttons; a busy laser shows Start with the note.</summary>
    [Fact]
    public Task Each_laser_status_shows_its_own_buttons() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, laser) = await OpenAsync(server);
        model.SelectedOperator = model.Operators.First();
        await SelectAsync(laser, 1018);
        AssertButtons(window, "Start");

        await laser.StartCommand.ExecuteAsync(null);
        AssertButtons(window, "Pause", "Complete");
        await SelectAsync(laser, 1019); // the same laser runs 1018
        AssertButtons(window, "Start");
        Assert.Equal("Laser Ventis 2 already runs job 1018. Pause or complete that job first.", laser.BlockedNote);

        await SelectAsync(laser, 1018);
        await laser.PauseCommand.ExecuteAsync(null);
        AssertButtons(window, "Resume");
        await laser.ResumeCommand.ExecuteAsync(null);
        UiSession.Click(window, VisibleButton(window, "Complete"));
        AssertButtons(window, "Yes, complete", "No");
        UiSession.Click(window, VisibleButton(window, "Yes, complete"));
        await UiSession.WaitForAsync(() => laser.Queue.Items.All(r => r.JobId != 1018), "1018 leaves the open queue");
        laser.ShowCompleted = true;
        await UiSession.WaitForAsync(() => laser.Queue.Items.Any(r => r.JobId == 1018), "1018 with Task Complete");
        await SelectAsync(laser, 1018);
        AssertButtons(window);
        window.Close();
    });

    /// <summary>
    /// #16 and the gate of the smallest window: at 1024x700 the Time Worked list shows at least one full row with a
    /// refusal, the busy note, a saved edit, the Complete question or the cancel question; the buttons show without a
    /// scroll; nothing is cut off.
    /// </summary>
    [Fact]
    public Task At_1024x700_each_state_shows_a_row_of_Time_Worked_and_the_buttons() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, laser) = await OpenAsync(server, 1024, 700);
        model.SelectedOperator = model.Operators.First();
        await SelectAsync(laser, 1021);
        await laser.StartCommand.ExecuteAsync(null);
        await laser.PauseCommand.ExecuteAsync(null);
        await laser.ResumeCommand.ExecuteAsync(null); // two runs

        // 1018 on the busy laser: a saved edit, then the refused start; the note equals the refusal and shows once.
        await SelectAsync(laser, 1018);
        Combo(window, "Priority").SelectedItem = 2;
        await UiSession.WaitForAsync(() => laser.Header.Message == "Job 1018 is saved.", "the saved priority");
        await laser.StartCommand.ExecuteAsync(null);
        Assert.True(laser.IsMessageRefusal);
        AssertFits(window, laser, "Start");

        await SelectAsync(laser, 1021);
        UiSession.Click(window, VisibleButton(window, "Complete"));
        AssertFits(window, laser, "Yes, complete", "No");
        UiSession.Click(window, VisibleButton(window, "No"));

        Combo(window, "Job status").SelectedItem = JobStates.Canceled;
        Box(window, "Cancel reason").Text = "The customer canceled the order.";
        AssertFits(window, laser, "Pause", "Complete", "Yes, cancel the job", "No");
        window.Close();
    });

    // ---------------------------------------------------------------------------------------------------------------

    private static async Task<(MainWindow Window, MainViewModel Model, LaserQueuePage Laser)> OpenAsync(TestServer server, int width = 1400, int height = 860)
    {
        var opened = await UiSession.OpenAsync(server, width, height);
        ToolTip.SetServiceEnabled(opened.Window, false); // the test mouse moves and clicks at once; an open tooltip can take a click
        await UiSession.WaitForAsync(() => opened.Laser.Header.Status.Choices.Count > 0 && opened.Laser.Header.ShippingChoices.Count > 0, "the lists of Job Detail");
        return opened;
    }

    private static async Task SelectAsync(LaserQueuePage laser, int jobId)
    {
        laser.Queue.Selected = laser.Queue.Items.Single(r => r.JobId == jobId);
        await UiSession.WaitForAsync(() => laser.Job?.JobId == jobId && laser.Header.Job?.JobId == jobId, $"job {jobId}");
    }

    private static LaserQueueView View(Window window) => window.GetLogicalDescendants().OfType<LaserQueueView>().Single();

    private static ComboBox Combo(Window window, string name) =>
        View(window).GetLogicalDescendants().OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == name);

    private static TextBox Box(Window window, string name) =>
        View(window).GetLogicalDescendants().OfType<TextBox>().Single(t => AutomationProperties.GetName(t) == name);

    private static string? Text(Window window, string name) =>
        View(window).GetLogicalDescendants().OfType<TextBlock>().Single(t => AutomationProperties.GetName(t) == name).Text;

    private static Border MessageInJobDetail(Window window) =>
        (Border)View(window).GetLogicalDescendants().OfType<TextBlock>().Single(t => AutomationProperties.GetName(t) == "Job detail message").Parent!;

    /// <summary>The text of the read-only field to the right of a label of Job Detail.</summary>
    private static string? Field(Window window, string label)
    {
        var panel = View(window).GetLogicalDescendants().OfType<Shared.JobDetailPanel>().Single();
        var name = panel.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("label") && t.Text == label);
        var (row, column) = (Grid.GetRow(name), Grid.GetColumn(name) + 1);
        var field = panel.GetLogicalDescendants().OfType<ContentControl>().Single(c => c.Classes.Contains("field") && Grid.GetRow(c) == row && Grid.GetColumn(c) == column);
        return field.Content?.ToString();
    }

    private static Button VisibleButton(Window window, string text) =>
        View(window).GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == text && b.IsEffectivelyVisible);

    /// <summary>The buttons of the laser commands that show, in their order.</summary>
    private static void AssertButtons(Window window, params string[] expected)
    {
        UiSession.Settle(window);
        string[] commands = ["Start", "Resume", "Pause", "Complete", "Yes, complete", "No"];
        var laserPanel = View(window).GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("action") && b.IsEffectivelyVisible && commands.Contains(b.Content as string))
            .Select(b => (string)b.Content!).ToList();
        Assert.Equal(expected, laserPanel);
    }

    private static void AssertFits(Window window, LaserQueuePage laser, params string[] buttons)
    {
        UiSession.Settle(window);
        var view = View(window);
        var cut = LayoutCheck.CutOff(window, view);
        Assert.True(cut.Count == 0, string.Join("\n", cut));
        foreach (var scroll in view.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible && s.TemplatedParent is not (ListBox or TextBox)))
            Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5, $"A scroll viewer scrolls: extent {scroll.Extent}, viewport {scroll.Viewport}.");

        // Time Worked: at least one full row, inside its own part of the panel (not under the message or the buttons).
        var times = view.GetLogicalDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == "Time worked");
        var row = view.GetLogicalDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == "Laser queue").ContainerFromIndex(0)!.Bounds.Height;
        Assert.True(times.Bounds.Height >= row - 0.5, $"Time Worked is {times.Bounds.Height:0.0} high; a row needs {row:0.0}.");
        var block = LayoutCheck.Box(window, times.GetVisualParent()!);
        Assert.True(LayoutCheck.Box(window, times).Bottom <= block.Bottom + 0.5, "Time Worked goes under the next part of the panel.");
        if (laser.Job?.LaserRuns.Count > 0)
            Assert.True(times.ContainerFromIndex(0)!.Bounds.Height <= times.Bounds.Height + 0.5, "The first run is not shown in full.");
        foreach (var text in buttons)
        {
            var button = VisibleButton(window, text);
            Assert.True(LayoutCheck.Box(window, button).Bottom <= window.ClientSize.Height, $"{text} is below the window.");
        }
        var items = view.GetLogicalDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == "Items on order");
        Assert.True(items.Bounds.Height >= row - 0.5, $"Items on Order is {items.Bounds.Height:0.0} high; a row needs {row:0.0}.");
    }

    /// <summary>Changes a job in the database without a change event, as a change whose event is lost.</summary>
    private static Task StaleChangeAsync(TestServer server, int jobId) => Sql(server,
        "UPDATE job SET description = 'Changed meanwhile', row_version = row_version + 1 WHERE job_id = $id", ("$id", jobId));

    private static Task SetNotesAsync(TestServer server, string sheet, string notes) => Sql(server,
        "UPDATE cut_sheet SET notes = $notes WHERE cut_sheet_id = $sheet", ("$notes", notes), ("$sheet", sheet));

    private static Task Sql(TestServer server, string sql, params (string Name, object Value)[] values) => Task.Run(() =>
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={server.DatabasePath}");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in values) command.Parameters.AddWithValue(name, value);
        Assert.Equal(1, command.ExecuteNonQuery());
    });
}
