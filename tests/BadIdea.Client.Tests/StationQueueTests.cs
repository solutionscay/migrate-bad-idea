using System.Net.Http.Json;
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
/// UI-08 Station Queue: the five buttons after Queues > Laser (T-06-01), the buttons of each task state (T-06-05), the
/// filters of each process (T-06-11), live updates in a second client, an old version, the smallest and the largest
/// windows, and the flow of the issue from the laser to the end of the job. In the export, job 1014 has BRENT2 and
/// KC0016 at the brake, and BRENT at finishing; 1015 has BRENT2 and KC0016 at the brake.
/// </summary>
public class StationQueueTests
{
    /// <summary>T-06-01: each station button opens its own queue, shows which screen is open, and the filters use its process.</summary>
    [Fact]
    public Task Each_station_button_opens_its_own_queue() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await OpenAsync(server);
        var buttons = window.GetLogicalDescendants().OfType<NavigationBar>().Single().PageButtons.ToList();
        var expected = new Dictionary<string, int> { ["Brake"] = 4, ["Weld"] = 9, ["Blast"] = 0, ["Tap"] = 0, ["Finishing"] = 3 };
        foreach (var station in Stations.All)
        {
            var button = buttons.Single(b => AutomationProperties.GetName(b) == $"Queues, {station}");
            Assert.True(button.IsEffectivelyEnabled);
            UiSession.Click(window, button);
            var page = Assert.IsType<StationQueuePage>(model.CurrentPage);
            Assert.Equal((PageKeys.Queue(station.ToLowerInvariant()), $"{station} Queue", $"Bad Idea - {station} Queue"), (page.Key, page.Title, model.Title));
            Assert.Equal([button], buttons.Where(b => b.Classes.Contains("current")));
            await UiSession.WaitForAsync(() => page.Queue.Found == expected[station] && (expected[station] == 0 || page.TaskDetail is not null), $"the {station} queue");
            UiSession.Settle(window);
            Assert.All(page.Queue.Items, r => Assert.Equal((station, TaskStates.Ready), (r.Task, r.TaskStatus)));
            var view = View(window);
            Assert.Equal($"{station} Queue", view.GetLogicalDescendants().OfType<FilterBlock>().Single().Title);
            Assert.Contains(view.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == $"{station} Detail" && t.IsEffectivelyVisible);
            Assert.Contains(view.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == $"{station} Date" && t.Classes.Contains("label") && t.IsEffectivelyVisible);
            Assert.Equal($"{station} Status", page.Queue.Columns[5].Name);
            if (expected[station] == 0)
                Assert.Equal($"No {station.ToLowerInvariant()} tasks ready.", page.Queue.EmptyText);
        }
        window.Close();
    });

    /// <summary>
    /// The gate of the shared parts: the page frame and rows, the record toolbar on the main list, the filter block,
    /// Job Detail with the header edits, the shared Time Worked panel of #16, the image panel, and each list a ListTable.
    /// </summary>
    [Fact]
    public Task The_station_queue_uses_the_shared_parts() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await OpenAsync(server);
        var page = await OpenStationAsync(model, Stations.Weld);
        await SelectAsync(page, 1007, "BRENT2");
        UiSession.Settle(window);
        var view = View(window);
        var parts = view.GetLogicalDescendants().ToList();

        Assert.IsType<PageFrame>(window.Content);
        Assert.Single(parts.OfType<PageRows>());
        Assert.Same(page.Queue, Assert.Single(parts.OfType<Records.RecordToolbar>()).DataContext);
        Assert.Equal("Weld Queue", Assert.Single(parts.OfType<FilterBlock>()).Title);
        Assert.Same(page.Header, Assert.Single(parts.OfType<JobDetailPanel>()).DataContext);
        Assert.Equal(page.Header.Job?.JobId, page.TaskDetail?.JobId);
        Assert.Same(page.Times, Assert.Single(parts.OfType<TimeWorkedPanel>()).DataContext); // #10: the editor of the screen
        Assert.Same(page.TaskDetail!.Times, page.Times.Entries);
        var image = Assert.Single(parts.OfType<ImagePanel>());
        Assert.Equal(("Weld Image", true), (image.Title, image.Source is not null));
        var lists = parts.OfType<ListBox>().Where(l => l.IsEffectivelyVisible).ToList();
        Assert.Equal(["Items on order", "Station items", "Station queue", "Time worked", "Weld specs"],
            lists.Select(l => AutomationProperties.GetName(l)).Order(StringComparer.Ordinal));
        Assert.All(lists, l => Assert.True(ListTable.GetFillWidth(l), $"{AutomationProperties.GetName(l)} is not a ListTable."));
        window.Close();
    });

    /// <summary>
    /// T-06-05: a button shows only when the server permits the action. Complete asks first, with the process and the
    /// part. A line at a different station shows where it is, and no button. An old version is refused with a message.
    /// </summary>
    [Fact]
    public Task Each_task_state_shows_its_own_buttons() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await OpenAsync(server);
        model.SelectedOperator = model.Operators.First();
        var brake = await OpenStationAsync(model, Stations.Brake);
        await SelectAsync(brake, 1014, "BRENT2");
        Assert.Equal("Brake Profile 2", Field(window, "Profile"));
        AssertButtons(window, "Start");

        UiSession.Click(window, VisibleButton(window, "Start"));
        await UiSession.WaitForAsync(() => brake.TaskDetail?.TaskStatus == TaskStates.InWork && !brake.IsWorking, "In Work");
        AssertButtons(window, "Pause", "Complete");
        Assert.Equal("Job 1014, BRENT2: Brake started.", brake.Message);
        UiSession.Click(window, VisibleButton(window, "Pause"));
        await UiSession.WaitForAsync(() => brake.TaskDetail?.TaskStatus == TaskStates.Paused && !brake.IsWorking, "Paused");
        AssertButtons(window, "Resume");
        UiSession.Click(window, VisibleButton(window, "Resume"));
        await UiSession.WaitForAsync(() => brake.TaskDetail?.TaskStatus == TaskStates.InWork && !brake.IsWorking, "In Work again");
        Assert.Equal(2, TimeRows(window));

        UiSession.Click(window, VisibleButton(window, "Complete"));
        AssertButtons(window, "Yes, complete", "No");
        Assert.Equal("Complete Brake for BRENT2? The next step becomes ready.", Text(window, "Complete question"));
        UiSession.Click(window, VisibleButton(window, "No"));
        AssertButtons(window, "Pause", "Complete");
        UiSession.Click(window, VisibleButton(window, "Complete"));
        UiSession.Click(window, VisibleButton(window, "Yes, complete"));
        await UiSession.WaitForAsync(() => brake.Queue.Items.All(r => r.ProductId != "BRENT2" || r.JobId != 1014), "the line leaves the brake queue");
        Assert.Equal("Job 1014, BRENT2: Brake is complete.", brake.Message);

        // Task Complete: the line is at the weld now; no button.
        brake.ShowCompleted = true;
        await UiSession.WaitForAsync(() => brake.Queue.Items.Any(r => r.JobId == 1014 && r.ProductId == "BRENT2"), "Task Complete");
        await SelectAsync(brake, 1014, "BRENT2");
        AssertButtons(window);
        Assert.Equal("Line is at Weld.", Text(window, "Line note"));
        Assert.Equal("Weld", brake.TaskDetail!.Lines.Single(l => l.ProductId == "BRENT2").Status);

        // An old version: the task changed without an event. The server refuses, and the screen shows the task as it is now.
        brake.ShowCompleted = false;
        await UiSession.WaitForAsync(() => brake.Queue.Items.Any(r => r.JobId == 1015 && r.ProductId == "BRENT2"), "the open queue");
        await SelectAsync(brake, 1015, "BRENT2");
        // A refresh of the page that still runs (Task Complete off) could read the task after the change below, and
        // the start would then send the new version. RefreshAsync waits for it, so the screen shows the old version.
        await brake.RefreshAsync(model.Client!);
        var version = brake.TaskDetail!.Version;
        await SqlAsync(server, "UPDATE sub_job_task SET row_version = row_version + 1 WHERE id = " + brake.TaskDetail.TaskId);
        UiSession.Click(window, VisibleButton(window, "Start"));
        await UiSession.WaitForAsync(() => !brake.IsWorking && brake.IsMessageRefusal, "the refusal");
        Assert.StartsWith("A different client changed the Brake task of BRENT2 in job 1015.", brake.Message);
        Assert.Equal(version + 1, brake.TaskDetail!.Version);
        Assert.Equal(TaskStates.Ready, brake.TaskDetail.TaskStatus);
        UiSession.Click(window, VisibleButton(window, "Start"));
        await UiSession.WaitForAsync(() => brake.TaskDetail?.TaskStatus == TaskStates.InWork, "the second start works");
        window.Close();
    });

    /// <summary>
    /// T-06-11: the filters, quick find, "Task Complete" and Reset of each process. The status filter uses the job status.
    /// The weld panel shows the specifications and images of the selected weld profile; tap tooling and finishing images too.
    /// </summary>
    [Fact]
    public Task The_filters_of_each_process_and_its_station_panel() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await OpenAsync(server);
        var weld = await OpenStationAsync(model, Stations.Weld);
        weld.FilterJobId = "1015";
        Assert.Equal(["KC0015", "KC0017"], weld.Queue.Items.Select(r => r.ProductId));
        weld.FilterJobId = "";
        weld.FilterProduct = "kc0017";
        Assert.Equal([1015, 1009], weld.Queue.Items.Select(r => r.JobId)); // due 4/25 before 4/26
        weld.FilterStatus = JobStates.OnHold;
        Assert.Empty(weld.Queue.Items);
        UiSession.Click(window, View(window).GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Reset" && b.IsEffectivelyVisible));
        Assert.Equal((9, "", "", null), (weld.Queue.Found, weld.FilterJobId, weld.FilterProduct, weld.FilterStatus));
        weld.ShowCompleted = true;
        await UiSession.WaitForAsync(() => weld.Queue.Items.Count > 0 && weld.Queue.Items.All(r => r.TaskStatus == TaskStates.Completed), "completed weld tasks");
        Assert.All(weld.Queue.Items, r => Assert.Equal("Weld", r.Task));
        weld.ShowCompleted = false;
        await UiSession.WaitForAsync(() => weld.Queue.Items.All(r => r.TaskStatus == TaskStates.Ready), "the open weld queue");

        // Weld: the profiles of the part; the selected one shows its specifications and its images.
        await SelectAsync(weld, 1007, "BRENT2");
        Assert.Equal(["BrentWeldProfile1", "BrentWeldProfile2", "BrentWeldProfile3"], weld.TaskDetail!.Panel.Items.Select(i => i.Id).Take(3));
        Assert.Equal("BrentWeldProfile1", weld.SelectedItem?.Id);
        Assert.Equal(["Welder1 150 Wire4 Gas4", "Welder1 1509 Wire1 Gas1", "Welder2 100 Wire3 Gas3", "Welder2 90 Wire9 Gas9"],
            weld.Specs.Select(s => $"{s.WelderId} {s.Amperage:0} {s.Wire} {s.Gas}").Order(StringComparer.Ordinal));
        var specs = View(window).GetLogicalDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == "Weld specs");
        Assert.True(specs.IsEffectivelyVisible);
        var first = weld.Image.Image;
        Assert.NotNull(first);
        weld.SelectedItem = weld.TaskDetail.Panel.Items[2]; // BrentWeldProfile3: two images
        await UiSession.WaitForAsync(() => weld.Image.Image is not null && weld.Image.Image != first, "the image of profile 3");
        Assert.Equal("1 of 2", weld.ImageCaption);
        await weld.NextImageCommand.ExecuteAsync(null);
        Assert.Equal("2 of 2", weld.ImageCaption);

        // Tap: the tooling and its images; Finishing: the notes and the images; Brake: the step images with their text.
        var finishing = await OpenStationAsync(model, Stations.Finishing);
        await SelectAsync(finishing, 1006, "BRENT");
        Assert.Equal("Finishing Descriptions", Text(window, "Finishing notes"));
        Assert.Equal("1 of 2", finishing.ImageCaption);
        Assert.False(View(window).GetLogicalDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == "Weld specs").IsEffectivelyVisible);
        var brake = await OpenStationAsync(model, Stations.Brake);
        await SelectAsync(brake, 1014, "KC0016");
        Assert.Equal(("Brake Profile 6", "Sixth Test Brake Profile"), (brake.TaskDetail!.Panel.ProfileId, brake.TaskDetail.Panel.ProfileDescription));
        Assert.StartsWith("1 of ", brake.ImageCaption);
        Assert.Contains(": Step 1", brake.ImageCaption);
        window.Close();
    });

    /// <summary>
    /// The gate of live updates: a start in one client shows in the other without a click, and the selection of the
    /// other stays. A change of the header shows too. The flow of the issue: client A completes job 1018 on the laser;
    /// its lines show in the Brake queue of client B. After the last task the job is Completed and leaves the Master
    /// Job Queue.
    /// </summary>
    [Fact]
    public Task A_change_in_one_client_shows_in_the_other_and_a_job_goes_from_the_laser_to_the_end() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (windowA, modelA, laserA) = await OpenAsync(server);
        var (windowB, modelB, _) = await OpenAsync(server);
        modelA.SelectedOperator = modelA.Operators.First();
        modelB.SelectedOperator = modelB.Operators.Skip(1).First();
        var brakeA = await OpenStationAsync(modelA, Stations.Brake);
        var brakeB = await OpenStationAsync(modelB, Stations.Brake);
        await SelectAsync(brakeA, 1015, "KC0016");
        await SelectAsync(brakeB, 1015, "KC0016");

        await brakeA.StartCommand.ExecuteAsync(null);
        await UiSession.WaitForAsync(() => brakeB.TaskDetail?.TaskStatus == TaskStates.InWork
            && brakeB.Queue.Items.Single(r => r.JobId == 1015 && r.ProductId == "KC0016").TaskStatus == TaskStates.InWork, "B shows In Work");
        Assert.Equal((1015, "KC0016"), (brakeB.Queue.Selected?.JobId, brakeB.Queue.Selected?.ProductId));
        UiSession.Settle(windowB);
        Assert.Equal(1, TimeRows(windowB));
        AssertButtons(windowB, "Pause", "Complete");
        brakeA.Header.Priority = 3;
        await UiSession.WaitForAsync(() => brakeB.Header.Job?.Priority == 3 && brakeB.Queue.Items.All(r => r.JobId != 1015 || r.Priority == 3), "B shows the priority");
        Assert.Equal((1015, "KC0016"), (brakeB.Queue.Selected?.JobId, brakeB.Queue.Selected?.ProductId));

        // The flow: the laser in A, then the brake queue of B.
        laserA.Queue.Selected = laserA.Queue.Items.Single(r => r.JobId == 1018);
        await UiSession.WaitForAsync(() => laserA.Job?.JobId == 1018, "1018 in A");
        await laserA.StartCommand.ExecuteAsync(null);
        await laserA.CompleteCommand.ExecuteAsync(null);
        await UiSession.WaitForAsync(() => brakeB.Queue.Items.Count(r => r.JobId == 1018) == 3, "the lines of 1018 in the brake queue of B");
        await SelectAsync(brakeB, 1018, "BRENT");
        // Part 10002 has no step after the laser: its line is complete. The other three are at the brake.
        Assert.Equal(["10002 Completed", "BRENT Brake", "BRENT2 Brake", "KC0016 Brake"], brakeB.TaskDetail!.Lines.Select(l => $"{l.ProductId} {l.Status}"));
        UiSession.Settle(windowB);
        var items = View(windowB).GetLogicalDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == "Items on order");
        Assert.Equal(["Completed", "Brake", "Brake", "Brake"], items.GetVisualDescendants().OfType<ListBoxItem>()
            .Select(i => i.GetVisualDescendants().OfType<TextBlock>().Last().Text));

        // Every line through every station of its route, each step in the screen of its station.
        string[][] route = [["Brake", "BRENT"], ["Brake", "BRENT2"], ["Brake", "KC0016"], ["Weld", "BRENT"], ["Weld", "BRENT2"],
            ["Blast", "BRENT"], ["Blast", "BRENT2"], ["Tap", "BRENT2"], ["Finishing", "BRENT"], ["Finishing", "BRENT2"]];
        foreach (var step in route)
        {
            var page = await OpenStationAsync(modelB, step[0], wait: false);
            await UiSession.WaitForAsync(() => page.Queue.Items.Any(r => r.JobId == 1018 && r.ProductId == step[1]), $"{step[1]} at {step[0]}");
            Assert.Equal(JobStates.InProgress, page.Queue.Items.First(r => r.JobId == 1018).JobStatusId);
            await SelectAsync(page, 1018, step[1]);
            await page.StartCommand.ExecuteAsync(null);
            page.AskCompleteCommand.Execute(null);
            await page.CompleteCommand.ExecuteAsync(null);
            Assert.False(page.IsMessageRefusal, page.Message);
        }
        var last = (StationQueuePage)modelB.CurrentPage!;
        Assert.Equal("The line is complete.", last.LineNote);
        await UiSession.WaitForAsync(() => last.Header.Job?.JobStatusId == JobStates.Completed, "job 1018 Completed");
        Assert.All(last.TaskDetail!.Lines, l => Assert.Equal(TaskStates.Completed, l.Status));

        modelA.OpenPage(PageKeys.MasterJobQueue);
        var master = (MasterJobQueuePage)modelA.GetPage(PageKeys.MasterJobQueue);
        await UiSession.WaitForAsync(() => master.Jobs.Items.Count > 0 && master.Jobs.Items.All(r => r.JobId != 1018), "the Master Job Queue without 1018");
        windowA.Close();
        windowB.Close();
    });

    /// <summary>
    /// The gate of the window sizes and #16: at 1024x700 nothing is cut off and nothing scrolls, also with the
    /// Complete question; Time Worked shows a full row. At full screen there is no dead space.
    /// </summary>
    [Theory]
    [InlineData(1024, 700)]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)]
    public Task Each_station_fits_the_window(int width, int height) => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        // Work for the empty Blast and Tap queues: 1006 BRENT2 goes from Weld to Blast; 1014 BRENT2 from Brake to Tap.
        await PassAsync(server, "weld", 1006, "BRENT2");
        foreach (var station in new[] { "brake", "weld", "blast" }) await PassAsync(server, station, 1014, "BRENT2");
        var (window, model, _) = await OpenAsync(server, width, height);
        model.SelectedOperator = model.Operators.First();
        var lines = new Dictionary<string, (int, string)>
        {
            [Stations.Brake] = (1015, "BRENT2"), [Stations.Weld] = (1007, "BRENT2"), [Stations.Blast] = (1006, "BRENT2"),
            [Stations.Tap] = (1014, "BRENT2"), [Stations.Finishing] = (1006, "BRENT"),
        };
        foreach (var station in Stations.All)
        {
            var page = await OpenStationAsync(model, station);
            await SelectAsync(page, lines[station].Item1, lines[station].Item2);
            await page.StartCommand.ExecuteAsync(null); // a row in Time Worked and a message
            AssertFits(window, station, width, height, "Pause", "Complete");
            page.AskCompleteCommand.Execute(null);
            AssertFits(window, station, width, height, "Yes, complete", "No");
        }
        window.Close();
    });

    // ---------------------------------------------------------------------------------------------------------------

    private static async Task<(MainWindow Window, MainViewModel Model, LaserQueuePage Laser)> OpenAsync(TestServer server, int width = 1400, int height = 860)
    {
        var opened = await UiSession.OpenAsync(server, width, height);
        ToolTip.SetServiceEnabled(opened.Window, false); // the test mouse moves and clicks at once; an open tooltip can take a click
        return opened;
    }

    private static async Task<StationQueuePage> OpenStationAsync(MainViewModel model, string station, bool wait = true)
    {
        model.OpenPage(PageKeys.Queue(station.ToLowerInvariant()));
        var page = (StationQueuePage)model.GetPage(PageKeys.Queue(station.ToLowerInvariant()));
        if (wait) await UiSession.WaitForAsync(() => page.Queue.Items.Count > 0 && page.Header.Status.Choices.Count > 0, $"the {station} queue");
        return page;
    }

    private static async Task SelectAsync(StationQueuePage page, int jobId, string part)
    {
        page.Queue.Selected = page.Queue.Items.Single(r => r.JobId == jobId && r.ProductId == part);
        await UiSession.WaitForAsync(() => page.TaskDetail is { } t && t.JobId == jobId && t.ProductId == part && page.Header.Job?.JobId == jobId
            && (page.Images.Count == 0 || page.Image.Image is not null), $"{jobId} {part}");
    }

    private static StationQueueView View(Window window) =>
        window.GetLogicalDescendants().OfType<StationQueueView>().Single(v => v.IsEffectivelyVisible);

    private static string? Text(Window window, string name) =>
        View(window).GetLogicalDescendants().OfType<TextBlock>().Single(t => AutomationProperties.GetName(t) == name).Text;

    private static string? Field(Window window, string name) =>
        View(window).GetLogicalDescendants().OfType<ContentControl>().Single(c => AutomationProperties.GetName(c) == name).Content?.ToString();

    private static int TimeRows(Window window) =>
        View(window).GetLogicalDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == "Time worked").ItemCount;

    private static Button VisibleButton(Window window, string text) =>
        View(window).GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == text && b.IsEffectivelyVisible);

    private static void AssertButtons(Window window, params string[] expected)
    {
        UiSession.Settle(window);
        string[] commands = ["Start", "Resume", "Pause", "Complete", "Yes, complete", "No"];
        Assert.Equal(expected, View(window).GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("action") && b.IsEffectivelyVisible && commands.Contains(b.Content as string))
            .Select(b => (string)b.Content!));
    }

    private static void AssertFits(Window window, string station, int width, int height, params string[] buttons)
    {
        UiSession.Settle(window);
        var view = View(window);
        var cut = LayoutCheck.CutOff(window, view);
        Assert.True(cut.Count == 0, station + ": " + string.Join("\n", cut));
        foreach (var scroll in view.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible && s.TemplatedParent is not (ListBox or TextBox)))
            Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5 && scroll.Extent.Width <= scroll.Viewport.Width + 0.5,
                $"{station}: a scroll viewer scrolls: extent {scroll.Extent}, viewport {scroll.Viewport}.");

        var list = view.GetLogicalDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == "Station queue");
        var row = list.ContainerFromIndex(0)!.Bounds.Height;
        var times = view.GetLogicalDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == "Time worked");
        Assert.True(times.Bounds.Height >= row - 0.5, $"{station}: Time Worked is {times.Bounds.Height:0.0} high; a row needs {row:0.0}.");
        Assert.True(times.ContainerFromIndex(0)!.Bounds.Height <= times.Bounds.Height + 0.5, $"{station}: the first time entry is not shown in full.");
        var items = view.GetLogicalDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == "Items on order");
        Assert.True(items.Bounds.Height >= row - 0.5, $"{station}: Items on Order is {items.Bounds.Height:0.0} high.");
        foreach (var text in buttons)
            Assert.True(LayoutCheck.Box(window, VisibleButton(window, text)).Bottom <= window.ClientSize.Height, $"{station}: {text} is below the window.");

        // No dead space: the list and the panels reach the right side, the panels the bottom.
        const double maxGap = 32;
        Assert.InRange(width - LayoutCheck.Box(window, list).Right, 0, maxGap);
        var panels = view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("panel") && b.IsEffectivelyVisible)
            .Select(b => LayoutCheck.Box(window, b)).ToList();
        Assert.InRange(width - panels.Max(p => p.Right), 0, maxGap);
        Assert.InRange(height - panels.Max(p => p.Bottom), 0, maxGap);
        if (height >= 1080)
            Assert.True(list.Bounds.Height >= 5 * row, $"{station}: the list shows {list.Bounds.Height / row:0.0} rows; at least 5 must show.");
    }

    private static async Task PassAsync(TestServer server, string station, int jobId, string part)
    {
        using var http = new HttpClient { BaseAddress = server.Address };
        var rows = await http.GetFromJsonAsync<List<StationQueueRow>>($"api/v1/stations/{station}/queue", ApiJson.Options);
        var id = rows!.Single(r => r.JobId == jobId && r.ProductId == part).TaskId;
        foreach (var action in new[] { TaskActions.Start, TaskActions.Complete })
        {
            var task = await http.GetFromJsonAsync<StationTask>($"api/v1/tasks/{id}", ApiJson.Options);
            var response = await http.PostAsJsonAsync($"api/v1/tasks/{id}/{action}", new TaskCommand(task!.Version, 1), ApiJson.Options);
            response.EnsureSuccessStatusCode();
        }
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
