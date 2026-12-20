using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using BadIdea.Client.Pages;
using BadIdea.Client.Shared;
using BadIdea.Contracts;

namespace BadIdea.Client.Tests;

/// <summary>
/// #10: "Edit Time Worked" on the Laser Queue and on the station queues (OP-TIME-01), and the average time and the
/// estimate on the station queues (OP-TIME-02). In the export, part BRENT2 has an average Brake time of 33 seconds per
/// part; line BRENT2 of job 1015 has 6 parts and waits at the brake. Job 1006 is past the laser.
/// </summary>
public class TimeEditorTests
{
    /// <summary>
    /// The flow of the issue: a person opens the Brake queue and sees the average and the estimate of line BRENT2 of
    /// job 1015; works on it, corrects the start of the time record, and a second client shows the new average and
    /// estimate without a click, and its selection stays.
    /// </summary>
    [Fact]
    public Task A_corrected_time_changes_the_average_on_all_clients() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (windowA, modelA, _) = await OpenAsync(server);
        var (windowB, modelB, _) = await OpenAsync(server);
        modelA.SelectedOperator = modelA.Operators.First();
        var brakeA = await OpenStationAsync(modelA, Stations.Brake);
        var brakeB = await OpenStationAsync(modelB, Stations.Brake);
        await SelectAsync(brakeA, 1015, "BRENT2");
        await SelectAsync(brakeB, 1015, "BRENT2");
        UiSession.Settle(windowA);
        Assert.Equal(("0:00:33", "0:03:18", "0:00:00"), (Field(windowA, "Average time"), Field(windowA, "Estimated time"), Field(windowA, "Actual time")));
        Assert.False(EditButton(windowA).IsEffectivelyVisible); // no record yet: nothing to correct

        await brakeA.StartCommand.ExecuteAsync(null);
        await brakeA.PauseCommand.ExecuteAsync(null);
        await UiSession.WaitForAsync(() => brakeA.TaskDetail?.Times is [{ TimeStop: not null }], "a closed record");
        UiSession.Settle(windowA);
        UiSession.Click(windowA, EditButton(windowA));
        Assert.True(brakeA.Times.IsOpen);
        Assert.Same(brakeA.TaskDetail!.Times[0], brakeA.Times.Selected);
        AssertActionButtonsHidden(windowA);
        Assert.Equal("6", Box(windowA, "Edit quantity").Text);

        // Ten minutes earlier: (2494 s + about 600 s) / (76 + 6) parts = 38 s.
        var record = brakeA.TaskDetail.Times[0];
        Box(windowA, "Edit start").Text = TimeEditor.Text(record.TimeStart.AddMinutes(-10));
        UiSession.Click(windowA, Button(windowA, "Save"));
        await UiSession.WaitForAsync(() => brakeA.Times.Message == "The time record is saved." && brakeA.TaskDetail?.Times[0].Version == record.Version + 1, "the save");
        Assert.Equal(38.0, brakeA.TaskDetail!.AverageSeconds);
        Assert.Equal(record.TimeStart.AddMinutes(-10), brakeA.TaskDetail.Times[0].TimeStart, TimeSpan.FromSeconds(1));
        Assert.True(brakeA.TaskDetail.ActualSeconds >= 600);
        Assert.Equal(record.TimeStop, brakeA.TaskDetail.Times[0].TimeStop); // a field that the person did not change keeps its exact time

        await UiSession.WaitForAsync(() => brakeB.TaskDetail?.AverageSeconds == 38.0, "the new average in B");
        UiSession.Settle(windowB);
        Assert.Equal(("0:00:38", "0:03:48"), (Field(windowB, "Average time"), Field(windowB, "Estimated time")));
        Assert.Equal((1015, "BRENT2"), (brakeB.Queue.Selected?.JobId, brakeB.Queue.Selected?.ProductId));
        Assert.Equal(1, TimeRows(windowB));
        windowA.Close();
        windowB.Close();
    });

    /// <summary>The gate of the shared parts: the laser and the stations use the same editor control, and its list is a ListTable.</summary>
    [Fact]
    public Task The_laser_and_the_stations_use_the_same_editor() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, laser) = await OpenAsync(server);
        var panels = new List<TimeWorkedPanel>();
        UiSession.Settle(window);
        panels.Add(View(window).GetLogicalDescendants().OfType<TimeWorkedPanel>().Single());
        Assert.Same(laser.Times, panels[0].DataContext);
        Assert.False(laser.Times.HasQuantity);
        foreach (var station in Stations.All)
        {
            var page = await OpenStationAsync(model, station);
            UiSession.Settle(window);
            panels.Add(View(window).GetLogicalDescendants().OfType<TimeWorkedPanel>().Single());
            Assert.Same(page.Times, panels[^1].DataContext);
            Assert.True(page.Times.HasQuantity);
        }
        Assert.All(panels, panel =>
        {
            var list = panel.GetLogicalDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == "Time worked");
            Assert.True(ListTable.GetFillWidth(list));
            Assert.Single(panel.GetLogicalDescendants().OfType<TextBox>(), t => AutomationProperties.GetName(t) == "Edit start");
        });
        window.Close();
    });

    /// <summary>
    /// UI-07: on the laser, "Edit Time Worked" shows after the laser step is complete, as in FileMaker; a laser run has
    /// no quantity. A stop before the start is refused, the typed text stays, and the corrected value saves.
    /// </summary>
    [Fact]
    public Task The_laser_editor_shows_after_the_laser_step_and_refuses_a_stop_before_the_start() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, laser) = await OpenAsync(server);
        model.SelectedOperator = model.Operators.First();
        laser.Queue.Selected = laser.Queue.Items.Single(r => r.JobId == 1018);
        await UiSession.WaitForAsync(() => laser.Job?.JobId == 1018, "1018");
        await laser.StartCommand.ExecuteAsync(null);
        await laser.PauseCommand.ExecuteAsync(null);
        await UiSession.WaitForAsync(() => laser.Job?.LaserRuns is [{ TimeStop: not null }], "a run of 1018");
        UiSession.Settle(window);
        Assert.False(EditButton(window).IsEffectivelyVisible); // a run, but the laser step is not complete
        Assert.DoesNotContain(TimeActions.EditTimes, laser.Job!.AllowedActions);

        laser.ShowCompleted = true;
        await UiSession.WaitForAsync(() => laser.Queue.Items.Any(r => r.JobId == 1006), "the completed laser jobs");
        laser.Queue.Selected = laser.Queue.Items.Single(r => r.JobId == 1006);
        await UiSession.WaitForAsync(() => laser.Job?.JobId == 1006 && laser.Times.CanOpen, "1006");
        UiSession.Settle(window);
        UiSession.Click(window, EditButton(window));
        Assert.False(Box(window, "Edit quantity").IsEffectivelyVisible);
        var run = laser.Job!.LaserRuns[0];
        Assert.Same(run, laser.Times.Selected);
        Assert.Equal(TimeEditor.Text(run.TimeStop), Box(window, "Edit stop").Text);

        var early = TimeEditor.Text(run.TimeStart.AddMinutes(-1));
        Box(window, "Edit stop").Text = early;
        UiSession.Click(window, Button(window, "Save"));
        await UiSession.WaitForAsync(() => laser.Times is { IsMessageRefusal: true, IsWorking: false }, "the refusal");
        Assert.Equal("The stop time is before the start time.", laser.Times.Message);
        Assert.Equal(early, Box(window, "Edit stop").Text); // the typed text stays
        Assert.Equal(run, laser.Job!.LaserRuns[0]);

        var actual = laser.Job.ActualLaserSeconds;
        Box(window, "Edit stop").Text = TimeEditor.Text(run.TimeStop!.Value.AddMinutes(2));
        UiSession.Click(window, Button(window, "Save"));
        await UiSession.WaitForAsync(() => laser.Times.Message == "The time record is saved." && laser.Job?.ActualLaserSeconds > actual, "the save");
        Assert.Equal(actual + 120, laser.Job!.ActualLaserSeconds, 0);

        UiSession.Click(window, Button(window, "Close"));
        Assert.False(laser.Times.IsOpen);
        Assert.True(EditButton(window).IsEffectivelyVisible);
        window.Close();
    });

    /// <summary>
    /// An old version: the record changed without an event. The save is refused with a message, the typed text stays,
    /// and the screen reads the record again; the second save works. A wrong text gives a message and no request.
    /// The stop of an open record cannot be typed. A change in a different client shows at once, the selection stays.
    /// </summary>
    [Fact]
    public Task An_old_version_is_refused_and_the_typed_text_stays() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await OpenAsync(server);
        model.SelectedOperator = model.Operators.First();
        var brake = await OpenStationAsync(model, Stations.Brake);
        brake.ShowCompleted = true; // Task Complete: "Edit Time Worked" is there too
        await UiSession.WaitForAsync(() => brake.Queue.Items.Any(r => r.JobId == 1006 && r.ProductId == "BRENT"), "Task Complete");
        await SelectAsync(brake, 1006, "BRENT");
        UiSession.Settle(window);
        UiSession.Click(window, EditButton(window));
        brake.Times.Selected = brake.TaskDetail!.Times[1];
        UiSession.Settle(window);
        var record = brake.TaskDetail.Times[1];
        Assert.Equal(("", TimeEditor.Text(record.TimeStart)), (Box(window, "Edit quantity").Text, Box(window, "Edit start").Text));

        Box(window, "Edit start").Text = "not a time";
        UiSession.Click(window, Button(window, "Save"));
        Assert.StartsWith("The start must be a date and a time, for example ", brake.Times.Message);
        Assert.Equal(record.Version, (await TaskAsync(server, brake.TaskDetail.TaskId)).Times[1].Version);

        await brake.RefreshAsync(model.Client!); // no refresh still runs: it could read the new version below
        await SqlAsync(server, "UPDATE task_times SET row_version = row_version + 1 WHERE id = " + record.Id);
        var typed = TimeEditor.Text(record.TimeStart.AddSeconds(-90));
        Box(window, "Edit start").Text = typed;
        UiSession.Click(window, Button(window, "Save"));
        await UiSession.WaitForAsync(() => brake.Times is { IsMessageRefusal: true, IsWorking: false } && brake.Times.Selected?.Version == record.Version + 1, "the refusal");
        Assert.StartsWith("A different client changed the Brake time of BRENT in job 1006.", brake.Times.Message);
        UiSession.Settle(window);
        Assert.Equal(typed, Box(window, "Edit start").Text);
        Assert.Same(brake.TaskDetail!.Times[1], brake.Times.Selected);
        UiSession.Click(window, Button(window, "Save"));
        // The message comes with the answer of the save; the list shows the new start after the refresh that follows.
        await UiSession.WaitForAsync(() => brake.Times.Message == "The time record is saved."
            && brake.TaskDetail?.Times[1].TimeStart is { } start && Math.Abs((start - record.TimeStart.AddSeconds(-90)).TotalSeconds) < 1, "the second save and the refresh");
        Assert.Equal(record.TimeStart.AddSeconds(-90), brake.TaskDetail!.Times[1].TimeStart, TimeSpan.FromSeconds(1));

        // A correction in a different client: the list shows it without a click, the selected record stays.
        var other = brake.TaskDetail.Times[2];
        await EditAsync(server, other.Id, new TimeEntryEdit(other.Version, other.TimeStart, other.TimeStop!.Value.AddSeconds(30), null));
        await UiSession.WaitForAsync(() => brake.TaskDetail?.Times[2].Version == other.Version + 1, "the change of the other client");
        Assert.Same(brake.TaskDetail!.Times[1], brake.Times.Selected);
        Assert.True(brake.Times.IsOpen);

        // An open record: the stop cannot be typed.
        brake.ShowCompleted = false;
        await UiSession.WaitForAsync(() => brake.Queue.Items.Any(r => r.JobId == 1015 && r.ProductId == "BRENT2"), "the open queue");
        await SelectAsync(brake, 1015, "BRENT2");
        await brake.StartCommand.ExecuteAsync(null);
        await UiSession.WaitForAsync(() => brake.TaskDetail?.Times.Count == 1 && brake.Times.CanOpen, "an open record");
        UiSession.Settle(window);
        UiSession.Click(window, EditButton(window));
        UiSession.Settle(window);
        Assert.True(brake.Times.IsSelectedOpen);
        Assert.True(Box(window, "Edit stop").IsReadOnly);
        Assert.Equal("", Box(window, "Edit stop").Text);
        window.Close();
    });

    /// <summary>
    /// The gate of the window sizes, with the editor open: at 1024x700 nothing is cut off and nothing scrolls, Time
    /// Worked shows a full row, and Save is in the window. At full screen there is no dead space.
    /// </summary>
    [Theory]
    [InlineData(1024, 700)]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)]
    public Task The_editor_fits_the_window(int width, int height) => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, laser) = await OpenAsync(server, width, height);
        model.SelectedOperator = model.Operators.First();
        foreach (var station in Stations.All)
        {
            var page = await OpenStationAsync(model, station);
            page.ShowCompleted = true;
            await UiSession.WaitForAsync(() => page.Queue.Items.Count > 0 && page.Queue.Items.All(r => r.TaskStatus == TaskStates.Completed), $"Task Complete of {station}");
            foreach (var row in page.Queue.Items.ToList()) // the first completed task with a time record
            {
                await SelectAsync(page, row.JobId, row.ProductId);
                if (page.Times.CanOpen) break;
            }
            Assert.True(page.Times.CanOpen, $"{station}: no completed task with a time record");
            page.Times.OpenCommand.Execute(null);
            page.Times.StopText = TimeEditor.Text(page.Times.Selected!.TimeStart.AddSeconds(-1));
            await page.Times.SaveCommand.ExecuteAsync(null); // a refusal message under the form
            Assert.True(page.Times.IsMessageRefusal, page.Times.Message);
            AssertFits(window, station, width, height);
        }

        model.OpenPage(PageKeys.LaserQueue);
        laser.ShowCompleted = true;
        await UiSession.WaitForAsync(() => laser.Queue.Items.Any(r => r.JobId == 1006), "the completed laser jobs");
        laser.Queue.Selected = laser.Queue.Items.Single(r => r.JobId == 1006);
        await UiSession.WaitForAsync(() => laser.Job?.JobId == 1006 && laser.Times.CanOpen, "1006");
        laser.Times.OpenCommand.Execute(null);
        laser.Times.StopText = "not a time";
        await laser.Times.SaveCommand.ExecuteAsync(null);
        AssertFits(window, "Laser", width, height);
        window.Close();
    });

    // ---------------------------------------------------------------------------------------------------------------

    private static async Task<(MainWindow Window, MainViewModel Model, LaserQueuePage Laser)> OpenAsync(TestServer server, int width = 1400, int height = 860)
    {
        var opened = await UiSession.OpenAsync(server, width, height);
        ToolTip.SetServiceEnabled(opened.Window, false); // the test mouse moves and clicks at once; an open tooltip can take a click
        return opened;
    }

    private static async Task<StationQueuePage> OpenStationAsync(MainViewModel model, string station)
    {
        model.OpenPage(PageKeys.Queue(Stations.Key(station)));
        var page = (StationQueuePage)model.GetPage(PageKeys.Queue(Stations.Key(station)));
        await UiSession.WaitForAsync(() => page.Queue.Items.Count > 0 && page.Header.Status.Choices.Count > 0 || station is Stations.Blast or Stations.Tap, $"the {station} queue");
        return page;
    }

    private static async Task SelectAsync(StationQueuePage page, int jobId, string part)
    {
        page.Queue.Selected = page.Queue.Items.Single(r => r.JobId == jobId && r.ProductId == part);
        await UiSession.WaitForAsync(() => page.TaskDetail is { } t && t.JobId == jobId && t.ProductId == part && page.Header.Job?.JobId == jobId, $"{jobId} {part}");
    }

    private static Control View(Window window) =>
        window.GetLogicalDescendants().OfType<UserControl>().Single(v => v is StationQueueView or LaserQueueView && v.IsEffectivelyVisible);

    private static string? Field(Window window, string name) =>
        View(window).GetLogicalDescendants().OfType<ContentControl>().Single(c => AutomationProperties.GetName(c) == name).Content?.ToString();

    private static TextBox Box(Window window, string name) =>
        View(window).GetLogicalDescendants().OfType<TextBox>().Single(t => AutomationProperties.GetName(t) == name);

    private static Button EditButton(Window window) =>
        View(window).GetLogicalDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "Edit Time Worked");

    private static Button Button(Window window, string text) =>
        View(window).GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == text && b.IsEffectivelyVisible);

    private static int TimeRows(Window window) =>
        View(window).GetLogicalDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == "Time worked").ItemCount;

    private static void AssertActionButtonsHidden(Window window)
    {
        UiSession.Settle(window);
        string[] commands = ["Start", "Resume", "Pause", "Complete"];
        Assert.DoesNotContain(View(window).GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && commands.Contains(b.Content as string));
    }

    private static void AssertFits(Window window, string screen, int width, int height)
    {
        UiSession.Settle(window);
        var view = View(window);
        var cut = LayoutCheck.CutOff(window, view);
        Assert.True(cut.Count == 0, screen + ": " + string.Join("\n", cut));
        foreach (var scroll in view.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible && s.TemplatedParent is not (ListBox or TextBox)))
            Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5 && scroll.Extent.Width <= scroll.Viewport.Width + 0.5,
                $"{screen}: a scroll viewer scrolls: extent {scroll.Extent}, viewport {scroll.Viewport}.");
        var times = view.GetLogicalDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == "Time worked");
        var row = times.ContainerFromIndex(0)!.Bounds.Height;
        Assert.True(times.Bounds.Height >= row - 0.5, $"{screen}: Time Worked is {times.Bounds.Height:0.0} high; a row needs {row:0.0}.");
        foreach (var text in new[] { "Save", "Close" })
            Assert.True(LayoutCheck.Box(window, Button(window, text)).Bottom <= window.ClientSize.Height, $"{screen}: {text} is below the window.");
        var message = view.GetLogicalDescendants().OfType<TextBlock>().Single(t => AutomationProperties.GetName(t) == "Time editor message");
        Assert.True(message.IsEffectivelyVisible && LayoutCheck.Box(window, message).Bottom <= window.ClientSize.Height, $"{screen}: the message of the editor is not in the window.");

        // No dead space: the panels reach the right side and the bottom.
        const double maxGap = 32;
        var panels = view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("panel") && b.IsEffectivelyVisible)
            .Select(b => LayoutCheck.Box(window, b)).ToList();
        Assert.InRange(width - panels.Max(p => p.Right), 0, maxGap);
        Assert.InRange(height - panels.Max(p => p.Bottom), 0, maxGap);
    }

    private static async Task<StationTask> TaskAsync(TestServer server, long taskId)
    {
        using var http = new HttpClient { BaseAddress = server.Address };
        return (await System.Net.Http.Json.HttpClientJsonExtensions.GetFromJsonAsync<StationTask>(http, $"api/v1/tasks/{taskId}", ApiJson.Options))!;
    }

    private static async Task EditAsync(TestServer server, long id, TimeEntryEdit edit)
    {
        using var http = new HttpClient { BaseAddress = server.Address };
        var response = await System.Net.Http.Json.HttpClientJsonExtensions.PatchAsJsonAsync(http, $"api/v1/time-entries/{id}", edit, ApiJson.Options);
        response.EnsureSuccessStatusCode();
    }

    private static Task SqlAsync(TestServer server, string sql) => Task.Run(() =>
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={server.DatabasePath}");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        Assert.Equal(1, command.ExecuteNonQuery());
    });
}
