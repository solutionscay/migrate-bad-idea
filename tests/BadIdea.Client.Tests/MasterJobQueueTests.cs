using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using BadIdea.Client.Pages;
using BadIdea.Client.Records;
using BadIdea.Client.Shared;
using BadIdea.Contracts;

namespace BadIdea.Client.Tests;

/// <summary>
/// The Master Job Queue (UI-01) in the real window against a real server, and the status list and Cancel Job of it and
/// of Job Entry (OP-JOB-04, OP-JOB-05). The demo jobs 1018 to 1023 are In Queue; the export jobs 1006 to 1015 are In
/// Progress; job 1017 is Entry and has no lines.
/// </summary>
public class MasterJobQueueTests
{
    private static readonly string[] EntryStatuses = ["Canceled", "In Queue", "Entry", "On Hold", "Pending"];

    /// <summary>BR-SYS-01, the shared parts, and T-07-11 on the screen: the default list, the filters and the sort headers.</summary>
    [Fact]
    public Task The_client_opens_on_the_Master_Job_Queue_which_uses_the_shared_parts() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, view, page) = await OpenAsync(server);

        Assert.Same(page, model.CurrentPage); // the first screen, with no click
        Assert.Equal("Bad Idea - Master Job Queue", window.Title);
        var nav = window.GetLogicalDescendants().OfType<NavigationBar>().Single();
        Assert.Equal(PageKeys.MasterJobQueue, (string)Assert.Single(nav.PageButtons, b => b.Classes.Contains("current")).CommandParameter!);

        Assert.IsType<PageFrame>(window.Content);
        Assert.Single(view.GetLogicalDescendants().OfType<PageRows>());
        Assert.Same(page.Jobs, Assert.Single(view.GetLogicalDescendants().OfType<RecordToolbar>()).DataContext);
        Assert.Equal("Master Job Queue", Assert.Single(view.GetLogicalDescendants().OfType<FilterBlock>()).Title);
        var lists = view.GetLogicalDescendants().OfType<ListBox>().ToList();
        Assert.Equal(["Items on order", "Jobs", "Tasks"], lists.Select(AutomationProperties.GetName).Order());
        Assert.All(lists, list => Assert.True(ListTable.GetFillWidth(list), $"{AutomationProperties.GetName(list)} uses ListTable."));

        // BR-JOB-13: In Queue, Pending and In Progress; Entry (1017) is not in the list.
        Assert.Equal(16, page.Jobs.Items.Count);
        Assert.DoesNotContain(1017, page.Jobs.Items.Select(r => r.JobId));
        page.AnyStatus = true;
        await UiSession.WaitForAsync(() => page.Jobs.Items.Count == 17, "all 17 jobs");
        page.AnyStatus = false;
        page.FilterStatus = JobStates.Entry;
        await UiSession.WaitForAsync(() => page.Jobs.Items.Select(r => r.JobId).SequenceEqual([1017]), "the Entry job");
        page.FilterStatus = null;
        Box(view, "Filter by job ID").Text = "102";
        await UiSession.WaitForAsync(() => page.Jobs.Items.Select(r => r.JobId).SequenceEqual([1020, 1021, 1022, 1023]), "jobs 1020 to 1023");
        Box(view, "Filter by product").Text = "zzz";
        await UiSession.WaitForAsync(() => page.Jobs.EmptyText == "No jobs match.", "no job");
        UiSession.Click(window, view.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Reset"));
        await UiSession.WaitForAsync(() => page.Jobs.Items.Count == 16, "the default list again");

        // OD-06-07: "Customer" sorts by the customer, not by a different field.
        UiSession.Click(window, view.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("sort") && Equals((b.DataContext as ListColumn)?.Name, "Customer")));
        var customers = page.Jobs.Items.Select(r => r.Customer ?? "").ToList();
        Assert.Equal(customers.Order(StringComparer.CurrentCultureIgnoreCase), customers);
        window.Close();
    });

    /// <summary>
    /// The flow of the issue: the client opens on the Master Job Queue; a person selects job 1006, then a line, and sees
    /// the tasks of the line and the part image. A start on the laser in a second client changes the status here
    /// without a click; the selected job and line stay.
    /// </summary>
    [Fact]
    public Task A_line_shows_its_tasks_and_part_and_a_laser_start_in_another_client_shows_here() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, view, page) = await OpenAsync(server);

        // No line selected: the tasks of all lines (without the "Completed" pseudo-task), and no part.
        await SelectJobAsync(page, 1006);
        Assert.Equal(["BRENT", "BRENT2", "KC0012", "KC0016"], page.Job!.Lines.Select(l => l.ProductId));
        Assert.Equal(page.Job.Tasks.Count, page.Tasks.Count);
        Assert.DoesNotContain(page.Tasks, t => t.ProcessId == "Completed");
        Assert.Null(page.PartImage.Image);
        Assert.False(page.IsNotReleased);

        // A line: its tasks and its part.
        var lines = List(view, "Items on order");
        lines.SelectedItem = page.Job.Lines.Single(l => l.ProductId == "BRENT");
        await UiSession.WaitForAsync(() => page.PartImage.Image is not null, "the part image of BRENT");
        Assert.Equal(["Laser", "Brake", "Weld", "Blast", "Finishing"], page.Tasks.Select(t => t.ProcessId));
        Assert.All(page.Tasks, t => Assert.Equal("BRENT", t.ProductId));
        Assert.Equal("Test Part for Brent", page.SelectedLine?.ProductDescription);
        Assert.True(page.Tasks.Count < page.Job.Tasks.Count);

        // Show All: the tasks of all lines again, and no part.
        UiSession.Click(window, view.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Show All" && b.FindAncestorOfType<RecordToolbar>() is null));
        Assert.Equal(page.Job.Tasks.Count, page.Tasks.Count);
        Assert.Null(page.PartImage.Image);

        // Job 1018 and its line in this client; a second client starts it on the laser.
        await SelectJobAsync(page, 1018);
        Assert.Null(page.SelectedLine); // a different job has no selected line (FileMaker script 34)
        var line = page.Job!.Lines.First(l => l.ProductImageFileId is not null);
        lines.SelectedItem = line;
        await UiSession.WaitForAsync(() => page.PartImage.Image is not null, "the part image");
        Assert.Contains(page.Tasks, t => t.ProcessId == "Laser" && t.TaskStatusId == TaskStates.Ready);

        var (laserWindow, laserModel, laser) = await UiSession.OpenAsync(server);
        laserModel.SelectedOperator = laserModel.Operators.First();
        laser.Queue.Selected = laser.Queue.Items.Single(r => r.JobId == 1018);
        await UiSession.WaitForAsync(() => laser.Job?.JobId == 1018 && laser.Job.AllowedActions.Contains(LaserActions.Start), "job 1018 in the laser client");
        await laser.StartCommand.ExecuteAsync(null);
        Assert.False(laser.IsMessageRefusal, laser.Message);

        await UiSession.WaitForAsync(() => page.Job?.JobStatusId == JobStates.InProgress
            && page.Jobs.Items.Single(r => r.JobId == 1018).JobStatusId == JobStates.InProgress, "the status In Progress here");
        await UiSession.WaitForAsync(() => page.Tasks.Any(t => t.ProcessId == "Laser" && t.TaskStatusId == TaskStates.InWork), "the laser task in work");
        Assert.Equal(1018, page.Jobs.Selected?.JobId);
        Assert.Equal(line.ProductId, page.SelectedLine?.ProductId);
        Assert.Same(page.SelectedLine, lines.SelectedItem);
        Assert.Equal(JobStates.InProgress, Combo(view, "Job status").SelectedItem); // shown, though not in the list of the screen
        Assert.NotNull(page.PartImage.Image);
        laserWindow.Close();
        window.Close();
    });

    /// <summary>
    /// The gate of the cancel: a reason and a confirmation first; the job keeps the reason, leaves the queues (also in
    /// the other client, without a click) and cannot change any more. "Canceled" in the status list asks the same.
    /// </summary>
    [Fact]
    public Task Cancel_asks_for_a_reason_and_a_confirmation_and_the_job_leaves_the_queues() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, view, page) = await OpenAsync(server);
        var (laserWindow, _, laser) = await UiSession.OpenAsync(server);
        Assert.Contains(1018, laser.Queue.Items.Select(r => r.JobId));
        await SelectJobAsync(page, 1018);

        // "Canceled" in the status list asks; No closes the question and changes nothing.
        var status = Combo(view, "Job status");
        Assert.Equal(EntryStatuses, status.Items.Cast<string>());
        status.SelectedItem = JobStates.Canceled;
        Assert.True(page.Status.IsAskingCancel);
        Assert.False(Button(view, "Cancel Job").IsVisible);
        UiSession.Click(window, Button(view, "No"));
        Assert.False(page.Status.IsAskingCancel);
        Assert.Equal(JobStates.InQueue, status.SelectedItem);
        Assert.Equal(JobStates.InQueue, page.Job!.JobStatusId);

        // The button asks too. Without a reason, "Yes" is off.
        UiSession.Click(window, Button(view, "Cancel Job"));
        Assert.True(page.Status.IsAskingCancel);
        Assert.Contains("Cancel job 1018?", page.Status.CancelQuestion);
        var yes = Button(view, "Yes, cancel the job");
        Assert.False(yes.IsEffectivelyEnabled);
        Box(view, "Cancel reason").Text = "The customer canceled the order.";
        UiSession.Settle(window);
        Assert.True(yes.IsEffectivelyEnabled);
        UiSession.Click(window, yes);
        await UiSession.WaitForAsync(() => page.Message == "Job 1018 is canceled.", "the cancel");
        Assert.False(page.IsMessageRefusal);

        // The canceled job leaves the default list and the laser queue of the other client, without a click there.
        await UiSession.WaitForAsync(() => page.Jobs.Items.All(r => r.JobId != 1018), "1018 not in the default list");
        await UiSession.WaitForAsync(() => laser.Queue.Items.All(r => r.JobId != 1018), "1018 not in the laser queue");

        // With "Any status", the job shows its reason; it cannot change any more.
        page.AnyStatus = true;
        await UiSession.WaitForAsync(() => page.Jobs.Items.Any(r => r.JobId == 1018), "1018 with any status");
        await SelectJobAsync(page, 1018);
        Assert.Equal((JobStates.Canceled, "The customer canceled the order."), (page.Job!.JobStatusId, page.Job.CancelReason));
        UiSession.Settle(window);
        Assert.True(view.GetLogicalDescendants().OfType<ContentControl>().Single(c => AutomationProperties.GetName(c) == "Cancel reason of the job").IsEffectivelyVisible);
        Assert.False(Button(view, "Cancel Job").IsVisible);
        Assert.False(status.IsEffectivelyEnabled);
        laserWindow.Close();
        window.Close();
    });

    /// <summary>
    /// T-06-08 and live updates: a status from the list saves at once and shows in the other client, whose selection
    /// stays. An old version gives 409 stale_version: the page shows the job as it is now, and the typed reason stays.
    /// </summary>
    [Fact]
    public Task A_status_shows_in_the_other_client_and_an_old_version_keeps_the_typed_reason() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (windowA, _, viewA, pageA) = await OpenAsync(server);
        var (windowB, _, viewB, pageB) = await OpenAsync(server);
        await SelectJobAsync(pageA, 1019);
        await SelectJobAsync(pageB, 1019);
        List(viewB, "Items on order").SelectedItem = pageB.Job!.Lines.First();
        var lineB = pageB.SelectedLine!.ProductId;

        Combo(viewA, "Job status").SelectedItem = JobStates.Pending;
        await UiSession.WaitForAsync(() => pageA.Message == "Job 1019 is now \"Pending\".", "the status in A");
        await UiSession.WaitForAsync(() => pageB.Job?.JobStatusId == JobStates.Pending
            && pageB.Jobs.Items.Single(r => r.JobId == 1019).JobStatusId == JobStates.Pending, "the status in B");
        Assert.Equal((1019, lineB), (pageB.Jobs.Selected?.JobId, pageB.SelectedLine?.ProductId));
        Assert.Equal(JobStates.Pending, Combo(viewB, "Job status").SelectedItem);

        // B types a reason; a change that B does not learn (no event) makes B's version old.
        UiSession.Click(windowB, Button(viewB, "Cancel Job"));
        Box(viewB, "Cancel reason").Text = "Typed in B";
        await StaleChangeAsync(server, 1019);
        UiSession.Click(windowB, Button(viewB, "Yes, cancel the job"));
        await UiSession.WaitForAsync(() => pageB.IsMessageRefusal, "the refusal in B");
        Assert.Contains("A different client changed job 1019", pageB.Message);
        Assert.Equal("Typed in B", Box(viewB, "Cancel reason").Text);
        Assert.True(pageB.Status.IsAskingCancel);
        await UiSession.WaitForAsync(() => pageB.Job?.Description == "Changed meanwhile", "the job as it is now in B");
        Assert.Equal(JobStates.Pending, pageB.Job!.JobStatusId);

        // Yes again, with the version of now.
        UiSession.Click(windowB, Button(viewB, "Yes, cancel the job"));
        await UiSession.WaitForAsync(() => pageB.Message == "Job 1019 is canceled.", "the cancel in B");
        await UiSession.WaitForAsync(() => pageA.Jobs.Items.All(r => r.JobId != 1019), "1019 leaves the list of A");
        windowA.Close();
        windowB.Close();
    });

    /// <summary>T-06-08 on Job Entry: its own status list (OP-JOB-04), and a refused status shows the reason.</summary>
    [Fact]
    public Task Job_Entry_has_the_status_list_of_its_screen() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _, _) = await OpenAsync(server);
        model.OpenPage(PageKeys.JobEntry);
        var entry = (JobEntryPage)model.CurrentPage!;
        await UiSession.WaitForAsync(() => entry.Job is not null && entry.Status.Choices.Count > 0, "Job Entry");
        UiSession.Settle(window);
        var view = window.GetLogicalDescendants().OfType<JobEntryView>().Single();
        var status = Combo(view, "Job status");

        entry.Jobs.Selected = entry.Jobs.Items.Single(r => r.JobId == 1018);
        await UiSession.WaitForAsync(() => entry.Job?.JobId == 1018 && entry.Status.Choices.Count == 5, "job 1018");
        Assert.Equal(EntryStatuses, status.Items.Cast<string>());
        Assert.True(status.IsEffectivelyEnabled);

        // A released job cannot go back to Entry: the server refuses, and the list shows the status again.
        status.SelectedItem = JobStates.Entry;
        await UiSession.WaitForAsync(() => entry.IsMessageRefusal, "the refusal");
        Assert.Contains("cannot go back to \"Entry\"", entry.Message);
        await UiSession.WaitForAsync(() => Equals(status.SelectedItem, JobStates.InQueue), "In Queue again");

        // A permitted status saves at once.
        entry.AnyStatus = true;
        await UiSession.WaitForAsync(() => entry.Jobs.Items.Count == 17, "all jobs");
        status.SelectedItem = JobStates.OnHold;
        await UiSession.WaitForAsync(() => entry.Job?.JobStatusId == JobStates.OnHold
            && entry.Jobs.Items.Single(r => r.JobId == 1018).JobStatusId == JobStates.OnHold, "On Hold");
        Assert.Equal("Job 1018 is now \"On Hold\".", entry.Message);

        // A job without lines: the Master Job Queue says "Not released yet.".
        model.OpenPage(PageKeys.MasterJobQueue);
        var master = (MasterJobQueuePage)model.CurrentPage!;
        master.AnyStatus = true;
        await UiSession.WaitForAsync(() => master.Jobs.Items.Any(r => r.JobId == 1017), "1017");
        await SelectJobAsync(master, 1017);
        UiSession.Settle(window);
        var masterView = window.GetLogicalDescendants().OfType<MasterJobQueueView>().Single();
        Assert.Equal(2, masterView.GetVisualDescendants().OfType<TextBlock>().Count(t => t.Text == "Not released yet." && t.IsEffectivelyVisible));
        window.Close();
    });

    [Theory]
    [InlineData(1024, 700)]
    [InlineData(1400, 860)]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)]
    public Task Nothing_is_cut_off_and_the_page_fills_the_window(int width, int height) => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, view, page) = await OpenAsync(server, width, height);
        // The tallest state: a line and its part, the question of the cancel with a reason, and a message.
        await SelectJobAsync(page, 1006);
        page.SelectedLine = page.Job!.Lines.Single(l => l.ProductId == "BRENT");
        await UiSession.WaitForAsync(() => page.PartImage.Image is not null, "the part image");
        // First with the status of the job, "In Progress": one of the longest in the status list.
        UiSession.Settle(window);
        Assert.Equal("In Progress", page.Status.SelectedStatus);
        var cutBefore = LayoutCheck.CutOff(window, view);
        Assert.True(cutBefore.Count == 0, string.Join("\n", cutBefore));
        // Each text of the task table fits its cell and keeps a gap to the next cell, in the head and in the rows.
        var taskList = List(view, "Tasks");
        var taskGrids = new[] { (Grid)((Grid)taskList.GetVisualParent()!).Children.OfType<Grid>().First() }
            .Concat(taskList.GetRealizedContainers().Select(c => c.GetVisualDescendants().OfType<Grid>().First()));
        foreach (var grid in taskGrids)
        {
            var cells = grid.Children.OfType<TextBlock>().OrderBy(t => Grid.GetColumn(t)).ToList();
            for (var i = 0; i < cells.Count; i++)
            {
                var text = cells[i];
                if (text.TextTrimming == TextTrimming.None)
                    Assert.True(text.TextLayout.WidthIncludingTrailingWhitespace <= text.Bounds.Width + 0.5,
                        $"\"{text.Text}\" needs {text.TextLayout.WidthIncludingTrailingWhitespace:0.0} and has {text.Bounds.Width:0.0}.");
                if (i + 1 < cells.Count)
                    Assert.True(LayoutCheck.Box(window, text).Right + 4 <= LayoutCheck.Box(window, cells[i + 1]).Left,
                        $"\"{text.Text}\" touches \"{cells[i + 1].Text}\".");
            }
        }
        page.Status.AskCancelCommand.Execute(null);
        page.Status.Reason = "The customer canceled the order.";
        page.Message = "Job 1006 is now \"In Progress\".";
        UiSession.Settle(window);
        Assert.Equal(new Size(width, height), window.ClientSize);
        var cut = LayoutCheck.CutOff(window, view);
        Assert.True(cut.Count == 0, string.Join("\n", cut));

        foreach (var scroll in view.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible && s.TemplatedParent is not (ListBox or TextBox)))
            Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 0.5 && scroll.Extent.Height <= scroll.Viewport.Height + 0.5,
                $"A scroll viewer scrolls: extent {scroll.Extent}, viewport {scroll.Viewport}.");

        // No dead space: the list and the panels reach the right side and the bottom.
        var jobs = List(view, "Jobs");
        Assert.InRange(width - LayoutCheck.Box(window, jobs).Right, 0, LayoutCheck.MaxGap);
        var rowHeight = jobs.GetRealizedContainers().First().Bounds.Height;
        Assert.True(jobs.Bounds.Height >= 3 * rowHeight, $"The job list shows {jobs.Bounds.Height / rowHeight:0.0} rows; at least 3 must show.");
        Assert.True(List(view, "Tasks").Bounds.Height >= 5 * rowHeight, "The task list shows the 5 tasks of the line.");
        Assert.True(List(view, "Items on order").Bounds.Height >= rowHeight, "The line list shows a row.");
        var panels = view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("panel")).Select(b => LayoutCheck.Box(window, b)).ToList();
        Assert.InRange(width - panels.Max(p => p.Right), 0, LayoutCheck.MaxGap);
        Assert.InRange(height - panels.Max(p => p.Bottom), 0, LayoutCheck.MaxGap);
        var image = view.GetVisualDescendants().OfType<Image>().Single();
        var frame = (Control)image.GetVisualParent()!;
        Assert.True(image.Bounds.Width >= frame.Bounds.Width - 20 || image.Bounds.Height >= frame.Bounds.Height - 20,
            $"The part image is {image.Bounds.Size} in a frame of {frame.Bounds.Size}.");
        window.Close();
    });

    /// <summary>Job Entry with the cancel question open and "Canceled" in its status list: nothing is cut off.</summary>
    [Theory]
    [InlineData(1024, 700)]
    [InlineData(1920, 1080)]
    public Task Job_Entry_with_the_cancel_question_cuts_nothing_off(int width, int height) => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _, _) = await OpenAsync(server, width, height);
        model.OpenPage(PageKeys.JobEntry);
        var entry = (JobEntryPage)model.CurrentPage!;
        await UiSession.WaitForAsync(() => entry.Job is not null && entry.Status.Choices.Count > 0, "Job Entry");
        entry.Jobs.Selected = entry.Jobs.Items.Single(r => r.JobId == 1018);
        await UiSession.WaitForAsync(() => entry.Job?.JobId == 1018 && entry.Status.ShowCancelButton, "job 1018");
        entry.Status.AskCancelCommand.Execute(null);
        entry.Status.Reason = "The customer canceled the order.";
        UiSession.Settle(window);
        var view = window.GetLogicalDescendants().OfType<JobEntryView>().Single();
        Assert.Equal(JobStates.Canceled, Combo(view, "Job status").SelectedItem);
        var cut = LayoutCheck.CutOff(window, view);
        Assert.True(cut.Count == 0, string.Join("\n", cut));
        window.Close();
    });

    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>A connected main window as the person starts it: on the Master Job Queue, with its list loaded.</summary>
    private static async Task<(MainWindow Window, MainViewModel Model, MasterJobQueueView View, MasterJobQueuePage Page)> OpenAsync(
        TestServer server, int width = 1400, int height = 860)
    {
        var model = new MainViewModel(new ClientSettings { ServerAddress = server.Address.ToString(), IsSaved = true });
        var window = new MainWindow { DataContext = model, Width = width, Height = height };
        ToolTip.SetServiceEnabled(window, false); // the test mouse moves and clicks at once; an open tooltip can take a click
        window.Show();
        model.Start();
        var page = Assert.IsType<MasterJobQueuePage>(model.CurrentPage);
        await UiSession.WaitForAsync(() => model.IsConnected && page.Jobs.Items.Count > 0 && page.Status.Choices.Count > 0, "the Master Job Queue");
        UiSession.Settle(window);
        return (window, model, window.GetLogicalDescendants().OfType<MasterJobQueueView>().Single(), page);
    }

    private static async Task SelectJobAsync(MasterJobQueuePage page, int jobId)
    {
        page.Jobs.Selected = page.Jobs.Items.Single(r => r.JobId == jobId);
        await UiSession.WaitForAsync(() => page.Job?.JobId == jobId, $"job {jobId}");
    }

    private static ListBox List(Control view, string name) =>
        view.GetLogicalDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == name);

    private static TextBox Box(Control view, string name) =>
        view.GetLogicalDescendants().OfType<TextBox>().Single(t => AutomationProperties.GetName(t) == name);

    private static ComboBox Combo(Control view, string name) =>
        view.GetLogicalDescendants().OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == name);

    private static Button Button(Control view, string text) =>
        view.GetLogicalDescendants().OfType<Button>().Single(b => b.Content as string == text);

    /// <summary>Changes a job in the database without a change event, as a change whose event is lost.</summary>
    private static Task StaleChangeAsync(TestServer server, int jobId) => Task.Run(() =>
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={server.DatabasePath}");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "UPDATE job SET description = 'Changed meanwhile', row_version = row_version + 1 WHERE job_id = $id";
        command.Parameters.AddWithValue("$id", jobId);
        Assert.Equal(1, command.ExecuteNonQuery());
    });
}
