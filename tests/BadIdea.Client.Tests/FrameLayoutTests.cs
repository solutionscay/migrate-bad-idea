using System.Net.Http.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using BadIdea.Client.Pages;
using BadIdea.Client.Records;
using BadIdea.Client.Shared;
using BadIdea.Contracts;

namespace BadIdea.Client.Tests;

/// <summary>#17: the small flaws of the shared page frame at the smallest and the largest window.</summary>
public class FrameLayoutTests
{
    private static readonly string[] ListPages =
    [
        PageKeys.MasterJobQueue, PageKeys.JobEntry, PageKeys.CutSheetEntry, PageKeys.PartEntry, PageKeys.LaserQueue,
        .. Stations.All.Select(s => PageKeys.Queue(s.ToLowerInvariant())),
        PageKeys.LaserScheduling, // #11
        .. Stations.All.Select(s => PageKeys.Scheduling(s.ToLowerInvariant())),
    ];

    /// <summary>At 2560x1440 the filter fields stay together at the top, on each page with a filter block.</summary>
    [Fact]
    public Task The_filter_fields_stay_together_at_the_top_at_2560x1440() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await UiSession.OpenAsync(server, 2560, 1440);
        foreach (var key in ListPages)
        {
            model.OpenPage(key);
            UiSession.Settle(window);
            var block = window.GetVisualDescendants().OfType<FilterBlock>().Single(b => b.IsEffectivelyVisible);
            var fields = block.GetVisualDescendants().OfType<Control>()
                .Where(c => c is TextBox or ComboBox && c.IsEffectivelyVisible && c.TemplatedParent is null)
                .Select(c => Box(window, c)).OrderBy(b => b.Top).ToList();
            for (var i = 1; i < fields.Count; i++)
            {
                var gap = fields[i].Top - fields[i - 1].Bottom;
                Assert.True(gap <= 0.8 * fields[i].Height,
                    $"{key}: {gap:0} px between filter fields {i} and {i + 1}; the fields are {fields[i].Height:0} px high.");
            }
        }
        window.Close();
    });

    /// <summary>At 2560x1440 the two panels of Settings have the size of their contents, not of the page.</summary>
    [Fact]
    public Task The_Settings_panels_have_the_size_of_their_contents_at_2560x1440() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await UiSession.OpenAsync(server, 2560, 1440);
        model.OpenPage(PageKeys.Settings);
        UiSession.Settle(window);
        var view = window.GetLogicalDescendants().OfType<SettingsView>().Single();
        foreach (var panel in view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("panel")))
        {
            var contents = panel.GetVisualDescendants().OfType<Control>()
                .Where(c => c is TextBlock or Button or TextBox && c.IsEffectivelyVisible && c.TemplatedParent is null).Select(c => Box(window, c)).ToList();
            var used = contents.Max(c => c.Bottom) - contents.Min(c => c.Top);
            Assert.True(panel.Bounds.Height <= used + 120, $"A panel is {panel.Bounds.Height:0} px high for {used:0} px of contents.");
            Assert.True(panel.Bounds.Width <= 1700, $"A panel is {panel.Bounds.Width:0} px wide.");
        }
        window.Close();
    });

    /// <summary>At 1024x700 a text of a list row that ends with "..." has a tooltip with the full text.</summary>
    [Fact]
    public Task A_shortened_text_in_a_list_row_has_a_tooltip_with_the_full_text_at_1024x700() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, laser) = await UiSession.OpenAsync(server, 1024, 700);
        var list = Named<ListBox>(window, "Laser queue");
        var texts = list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.TextTrimming != Avalonia.Media.TextTrimming.None && t.IsEffectivelyVisible).ToList();
        Assert.Equal(laser.Queue.Items.Count, texts.Count); // the description of each row
        foreach (var text in texts)
        {
            Assert.False(string.IsNullOrEmpty(text.Text));
            Assert.Equal(text.Text, ToolTip.GetTip(text));
        }
        window.Close();
    });

    /// <summary>At 1024x700, with the laser queue sorted by Laser Status, the sort arrow shows completely and touches nothing.</summary>
    [Fact]
    public Task The_sort_arrow_shows_completely_at_1024x700() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, laser) = await UiSession.OpenAsync(server, 1024, 700);
        var view = window.GetVisualDescendants().OfType<LaserQueueView>().Single();
        var headers = view.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("sort")).ToList();
        UiSession.Click(window, headers.Single(b => (b.DataContext as ListColumn)?.Name == "Laser Status"));
        Assert.Equal("Laser Status", laser.Queue.Columns.Single(c => c.IsDescending is not null).Name);
        foreach (var header in headers)
        {
            var button = Box(window, header);
            foreach (var text in header.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)))
            {
                var box = Box(window, text);
                var needed = text.TextLayout.WidthIncludingTrailingWhitespace;
                Assert.True(text.TextTrimming != Avalonia.Media.TextTrimming.None || needed <= text.Bounds.Width + 0.5,
                    $"\"{text.Text}\" needs {needed:0.0} px and has {text.Bounds.Width:0.0}.");
                Assert.True(box.Left >= button.Left - 0.5 && box.Right <= button.Right + 0.5, $"\"{text.Text}\" at {box} is outside its header {button}.");
            }
        }
        var arrow = headers.Single(b => (b.DataContext as ListColumn)?.Name == "Laser Status").GetVisualDescendants().OfType<TextBlock>()
            .Single(t => t.Text is "▲" or "▼" || t.Text?.EndsWith('▲') == true);
        Assert.True(arrow.TextTrimming == Avalonia.Media.TextTrimming.None, "The arrow is never shortened.");
        window.Close();
    });

    /// <summary>At 1024x700 with the notice of a lost connection, the panels of the laser queue do not scroll and Start shows.</summary>
    [Fact]
    public Task The_action_buttons_show_without_a_scroll_when_the_connection_is_lost_at_1024x700() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await UiSession.OpenAsync(server, 1024, 700);
        model.ConnectionText = "The connection to the server is lost. Trying again...";
        model.HasConnectionProblem = true; // the notice of a lost connection, without a lost connection
        UiSession.Settle(window);
        Assert.True(model.ShowConnectionNotice);
        var view = window.GetVisualDescendants().OfType<LaserQueueView>().Single();
        foreach (var scroll in view.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible && s.TemplatedParent is not ListBox))
            Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5, $"The panels scroll: extent {scroll.Extent}, viewport {scroll.Viewport}.");
        var start = view.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Start" && b.IsEffectivelyVisible);
        var box = Box(window, start);
        var visible = box.Intersect(new Rect(window.ClientSize));
        foreach (var parent in start.GetVisualAncestors().OfType<Visual>())
            if (parent.ClipToBounds && parent != window) visible = visible.Intersect(Box(window, parent));
        Assert.True(visible.Height >= box.Height - 0.5 && visible.Width >= box.Width - 0.5, $"Start at {box} shows only {visible}.");
        window.Close();
    });

    /// <summary>
    /// At 1024x700 the #17 fixes of the shared frame hold on each list page, also on the screens added after #17: every
    /// sort arrow shows completely in its header, and every text of a list row that can end with "..." has a tooltip
    /// with the full text.
    /// </summary>
    [Fact]
    public Task The_sort_arrows_and_the_row_tooltips_hold_on_every_list_page_at_1024x700() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        await GiveWorkToEveryStationAsync(server);
        var (window, model, _) = await UiSession.OpenAsync(server, 1024, 700);
        foreach (var key in ListPages)
        {
            var view = await OpenListPageAsync(window, model, key);

            var headers = view.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("sort") && b.IsEffectivelyVisible).ToList();
            Assert.NotEmpty(headers);
            var columns = headers.Select(h => (ListColumn)h.DataContext!).ToList();
            var before = columns.Select(c => c.IsDescending).ToList();
            foreach (var column in columns) column.IsDescending = false; // every arrow at once; a sort shows only one
            UiSession.Settle(window);
            foreach (var header in headers)
            {
                var button = Box(window, header);
                var arrow = header.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "▲");
                var box = Box(window, arrow);
                Assert.True(arrow.IsEffectivelyVisible && arrow.TextTrimming == Avalonia.Media.TextTrimming.None, $"{key}: an arrow is hidden or shortened.");
                Assert.True(arrow.TextLayout.WidthIncludingTrailingWhitespace <= arrow.Bounds.Width + 0.5 && box.Left >= button.Left - 0.5 && box.Right <= button.Right + 0.5,
                    $"{key}: the arrow of \"{((ListColumn)header.DataContext!).Name}\" at {box} is not shown in full in its header {button}.");
            }
            for (var i = 0; i < columns.Count; i++) columns[i].IsDescending = before[i];

            var rows = view.GetVisualDescendants().OfType<ListBox>().Where(l => l.Classes.Contains("rows") && l.IsEffectivelyVisible).ToList();
            Assert.Contains(rows, l => l.ItemCount > 0);
            foreach (var text in rows.SelectMany(l => l.GetVisualDescendants().OfType<TextBlock>())
                         .Where(t => t.TextTrimming != Avalonia.Media.TextTrimming.None && t.IsEffectivelyVisible && t.TemplatedParent is null))
                Assert.True(Equals(text.Text, ToolTip.GetTip(text)), $"{key}: the row text \"{text.Text}\" has the tooltip \"{ToolTip.GetTip(text)}\".");
        }
        window.Close();
    });

    /// <summary>
    /// At 1024x700 the day panel of each scheduling screen (#11), with work for the shop's today: each column header
    /// shows in full and has a tooltip with the column's full name, and a shortened text of a day row has a tooltip with
    /// the full text; the other row texts (job, due date, priority, time) show in full.
    /// </summary>
    [Fact]
    public Task The_day_panel_headers_show_in_full_and_its_rows_have_tooltips_at_1024x700() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer(("Seed:DemoStations", "true")); // work at each station for today
        var (window, model, _) = await UiSession.OpenAsync(server, 1024, 700);
        foreach (var key in ListPages.Where(k => k.StartsWith("scheduling/", StringComparison.Ordinal)))
        {
            var view = await OpenListPageAsync(window, model, key);
            var panel = view.GetVisualDescendants().OfType<DayPanel>().Single();
            var day = (DaySchedule)panel.DataContext!;
            await UiSession.WaitForAsync(() => day.Rows.Count > 0, $"{key}: work for today");
            UiSession.Settle(window);

            var heads = panel.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("head") && t.IsEffectivelyVisible).ToList();
            Assert.Equal(6, heads.Count);
            foreach (var head in heads)
            {
                Assert.True(head.TextLayout.WidthIncludingTrailingWhitespace <= head.Bounds.Width + 0.5,
                    $"{key}: the header \"{head.Text}\" needs {head.TextLayout.WidthIncludingTrailingWhitespace:0.#} and has {head.Bounds.Width:0.#}.");
                Assert.True(ToolTip.GetTip(head) is string tip && tip.Length >= head.Text!.Length, $"{key}: the header \"{head.Text}\" has no tooltip with its name.");
            }

            var list = panel.GetVisualDescendants().OfType<ListBox>().Single();
            foreach (var text in list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.TextTrimming != Avalonia.Media.TextTrimming.None && t.IsEffectivelyVisible))
                Assert.True(Equals(text.Text, ToolTip.GetTip(text)), $"{key}: the day row text \"{text.Text}\" has the tooltip \"{ToolTip.GetTip(text)}\".");
            foreach (var text in list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.TextTrimming == Avalonia.Media.TextTrimming.None && t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)))
                Assert.True(text.TextLayout.WidthIncludingTrailingWhitespace <= text.Bounds.Width + 0.5, $"{key}: the day row text \"{text.Text}\" is cut off: it needs {text.TextLayout.WidthIncludingTrailingWhitespace:0.#} and has {text.Bounds.Width:0.#}.");
        }
        window.Close();
    });

    /// <summary>
    /// At 1024x700 with the notice of a lost connection, the panels of each list page do not scroll and each button of
    /// the page shows in full: PageRows takes the missing height from each part, also on the screens added after #17.
    /// </summary>
    [Fact]
    public Task Every_list_page_fits_without_a_scroll_when_the_connection_is_lost_at_1024x700() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        await GiveWorkToEveryStationAsync(server);
        var (window, model, _) = await UiSession.OpenAsync(server, 1024, 700);
        ToolTip.SetServiceEnabled(window, false);
        model.ConnectionText = "The connection to the server is lost. Trying again...";
        model.HasConnectionProblem = true; // the notice of a lost connection, without a lost connection
        foreach (var key in ListPages)
        {
            var view = await OpenListPageAsync(window, model, key);
            Assert.True(model.ShowConnectionNotice);
            var cut = LayoutCheck.CutOff(window, view);
            Assert.True(cut.Count == 0, key + ": " + string.Join("\n", cut));
            foreach (var scroll in view.GetVisualDescendants().OfType<ScrollViewer>()
                         .Where(s => s.IsEffectivelyVisible && s.TemplatedParent is not (ListBox or TextBox)))
                Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5, $"{key}: the panels scroll: extent {scroll.Extent}, viewport {scroll.Viewport}.");
            foreach (var button in view.GetVisualDescendants().OfType<Button>()
                         .Where(b => b.IsEffectivelyVisible && b.TemplatedParent is null && b.FindAncestorOfType<ListBoxItem>() is null))
            {
                var box = Box(window, button);
                var visible = box.Intersect(new Rect(window.ClientSize));
                foreach (var parent in button.GetVisualAncestors().OfType<Visual>())
                    if (parent.ClipToBounds && parent != window) visible = visible.Intersect(Box(window, parent));
                Assert.True(visible.Height >= box.Height - 0.5 && visible.Width >= box.Width - 0.5,
                    $"{key}: the button \"{button.Content}\" at {box} shows only {visible}.");
            }
        }
        window.Close();
    });

    /// <summary>
    /// At 1024x700 with the notice of a lost connection, the panels that show only after an action also fit: the print
    /// question after a Complete (#12) and the open time editor (#10), on the laser and on a station.
    /// </summary>
    [Fact]
    public Task The_print_question_and_the_time_editor_fit_when_the_connection_is_lost_at_1024x700() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, laser) = await UiSession.OpenAsync(server, 1024, 700);
        ToolTip.SetServiceEnabled(window, false);
        model.Printer.Open = _ => Task.FromResult(true); // no PDF program opens
        model.SelectedOperator = model.Operators.First();
        model.ConnectionText = "The connection to the server is lost. Trying again...";
        model.HasConnectionProblem = true; // the notice of a lost connection, without a lost connection

        // The laser: the print question after Complete, then the time editor of the completed job.
        laser.Queue.Selected = laser.Queue.Items.Single(r => r.JobId == 1018);
        await UiSession.WaitForAsync(() => laser.Job?.JobId == 1018 && laser.Header.Job?.JobId == 1018, "1018");
        await laser.StartCommand.ExecuteAsync(null);
        await laser.CompleteCommand.ExecuteAsync(null);
        Assert.True(laser.PrintQuestion.IsAsking);
        AssertFitsWithTheNotice(window, model, "laser, print question", "Yes, print", "No, thanks");
        laser.PrintQuestion.DeclineCommand.Execute(null);
        laser.ShowCompleted = true;
        await UiSession.WaitForAsync(() => laser.Queue.Items.Any(r => r.JobId == 1018), "the completed laser jobs");
        laser.Queue.Selected = laser.Queue.Items.Single(r => r.JobId == 1018);
        await UiSession.WaitForAsync(() => laser.Job?.JobId == 1018 && laser.Times.CanOpen, "the time of 1018");
        laser.Times.OpenCommand.Execute(null);
        AssertFitsWithTheNotice(window, model, "laser, time editor", "Save");

        // A station: the print question after Complete, then the time editor of the completed task.
        model.OpenPage(PageKeys.Queue("weld"));
        var weld = (StationQueuePage)model.GetPage(PageKeys.Queue("weld"));
        await UiSession.WaitForAsync(() => weld.Queue.Items.Any(r => r.JobId == 1006 && r.ProductId == "BRENT2") && weld.Header.Status.Choices.Count > 0, "the weld queue");
        weld.Queue.Selected = weld.Queue.Items.Single(r => r.JobId == 1006 && r.ProductId == "BRENT2");
        await UiSession.WaitForAsync(() => weld.TaskDetail is { JobId: 1006, ProductId: "BRENT2" } && weld.Header.Job?.JobId == 1006, "1006 BRENT2");
        await weld.StartCommand.ExecuteAsync(null);
        await weld.CompleteCommand.ExecuteAsync(null);
        Assert.True(weld.PrintQuestion.IsAsking);
        AssertFitsWithTheNotice(window, model, "weld, print question", "Yes, print", "No, thanks");
        weld.PrintQuestion.DeclineCommand.Execute(null);
        weld.ShowCompleted = true;
        await UiSession.WaitForAsync(() => weld.Queue.Items.Any(r => r.JobId == 1006 && r.ProductId == "BRENT2"), "the completed weld tasks");
        weld.Queue.Selected = weld.Queue.Items.Single(r => r.JobId == 1006 && r.ProductId == "BRENT2");
        await UiSession.WaitForAsync(() => weld.TaskDetail is { JobId: 1006, ProductId: "BRENT2" } && weld.Times.CanOpen, "the time of 1006 BRENT2");
        weld.Times.OpenCommand.Execute(null);
        AssertFitsWithTheNotice(window, model, "weld, time editor", "Save");
        window.Close();
    });

    /// <summary>
    /// At 1024x700 with the notice of a lost connection, the date fields of #11 fit while they are in use: a refused date
    /// shows the schedule message; on the queues it takes the place of the message of a command, and Pause and Complete show.
    /// </summary>
    [Fact]
    public Task The_schedule_fields_and_their_message_fit_when_the_connection_is_lost_at_1024x700() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, laser) = await UiSession.OpenAsync(server, 1024, 700);
        ToolTip.SetServiceEnabled(window, false);
        model.SelectedOperator = model.Operators.First();
        model.ConnectionText = "The connection to the server is lost. Trying again...";
        model.HasConnectionProblem = true; // the notice of a lost connection, without a lost connection

        await laser.StartCommand.ExecuteAsync(null); // the message of a command, and Pause and Complete
        laser.Schedule.LaserDate = "not a date";
        await laser.Schedule.SaveCommand.ExecuteAsync(null);
        Assert.True(laser.Schedule.IsMessageRefusal, laser.Schedule.Message);
        Assert.Null(laser.Message); // one message line: the schedule message took the place of "The laser started"
        AssertFitsWithTheNotice(window, model, "laser queue, schedule message", "Pause", "Complete");

        var weldKey = PageKeys.Queue("weld");
        await OpenListPageAsync(window, model, weldKey);
        var weld = (StationQueuePage)model.GetPage(weldKey);
        await weld.StartCommand.ExecuteAsync(null);
        weld.Date.Date = "not a date";
        await weld.Date.SaveCommand.ExecuteAsync(null);
        Assert.True(weld.Date.IsMessageRefusal, weld.Date.Message);
        Assert.Null(weld.Message);
        AssertFitsWithTheNotice(window, model, "weld queue, schedule message", "Pause", "Complete");

        await OpenListPageAsync(window, model, PageKeys.LaserScheduling);
        var laserSchedule = (LaserSchedulingPage)model.GetPage(PageKeys.LaserScheduling);
        laserSchedule.Schedule.LaserDate = "not a date";
        await laserSchedule.Schedule.SaveCommand.ExecuteAsync(null);
        Assert.True(laserSchedule.Schedule.IsMessageRefusal, laserSchedule.Schedule.Message);
        AssertFitsWithTheNotice(window, model, "laser scheduling, schedule message");

        var weldScheduleKey = PageKeys.Scheduling("weld");
        await OpenListPageAsync(window, model, weldScheduleKey);
        var weldSchedule = (StationSchedulingPage)model.GetPage(weldScheduleKey);
        weldSchedule.Date.Date = "not a date";
        await weldSchedule.Date.SaveCommand.ExecuteAsync(null);
        Assert.True(weldSchedule.Date.IsMessageRefusal, weldSchedule.Date.Message);
        AssertFitsWithTheNotice(window, model, "weld scheduling, schedule message");
        window.Close();
    });

    /// <summary>With the notice: no panel of the current page scrolls, nothing is cut off, and each button shows in full.</summary>
    private static void AssertFitsWithTheNotice(Window window, MainViewModel model, string what, params string[] mustShow)
    {
        UiSession.Settle(window);
        Assert.True(model.ShowConnectionNotice);
        var view = window.GetVisualDescendants().OfType<UserControl>().First(v => v.DataContext == model.CurrentPage && v.IsEffectivelyVisible); // the page, not a panel in it
        var cut = LayoutCheck.CutOff(window, view);
        Assert.True(cut.Count == 0, what + ": " + string.Join("\n", cut));
        foreach (var scroll in view.GetVisualDescendants().OfType<ScrollViewer>()
                     .Where(s => s.IsEffectivelyVisible && s.TemplatedParent is not (ListBox or TextBox)))
            Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5, $"{what}: the panels scroll: extent {scroll.Extent}, viewport {scroll.Viewport}.");
        var buttons = view.GetVisualDescendants().OfType<Button>()
            .Where(b => b.IsEffectivelyVisible && b.TemplatedParent is null && b.FindAncestorOfType<ListBoxItem>() is null).ToList();
        foreach (var text in mustShow) Assert.Contains(buttons, b => b.Content as string == text);
        foreach (var button in buttons)
        {
            var box = Box(window, button);
            var visible = box.Intersect(new Rect(window.ClientSize));
            foreach (var parent in button.GetVisualAncestors().OfType<Visual>())
                if (parent.ClipToBounds && parent != window) visible = visible.Intersect(Box(window, parent));
            Assert.True(visible.Height >= box.Height - 0.5 && visible.Width >= box.Width - 0.5, $"{what}: the button \"{button.Content}\" at {box} shows only {visible}.");
        }
    }

    /// <summary>Opens a list page and waits for its rows and the detail of its first row.</summary>
    private static async Task<Control> OpenListPageAsync(Window window, MainViewModel model, string key)
    {
        model.OpenPage(key);
        Control? view = null;
        await UiSession.WaitForAsync(() =>
        {
            UiSession.Settle(window);
            view = window.GetVisualDescendants().OfType<RecordToolbar>().SingleOrDefault(t => t.IsEffectivelyVisible)?.GetVisualAncestors()
                .OfType<UserControl>().FirstOrDefault();
            return view is not null && view.DataContext == model.CurrentPage
                && view.GetVisualDescendants().OfType<RecordToolbar>().Single().DataContext is RecordList { Found: > 0, Position: not null };
        }, $"the rows of {key}");
        await Task.Delay(300); // the detail of the selected row
        UiSession.Settle(window);
        return view!;
    }

    /// <summary>
    /// The load has no work for Blast and Tap. 1006 BRENT2 goes from Weld to Blast, 1014 BRENT2 from Brake to Tap, so
    /// each station queue has rows.
    /// </summary>
    private static async Task GiveWorkToEveryStationAsync(TestServer server)
    {
        using var http = new HttpClient { BaseAddress = server.Address };
        foreach (var (station, job) in new[] { ("weld", 1006), ("brake", 1014), ("weld", 1014), ("blast", 1014) })
        {
            var rows = await http.GetFromJsonAsync<List<StationQueueRow>>($"api/v1/stations/{station}/queue", ApiJson.Options);
            var id = rows!.Single(r => r.JobId == job && r.ProductId == "BRENT2").TaskId;
            foreach (var action in new[] { TaskActions.Start, TaskActions.Complete })
            {
                var task = await http.GetFromJsonAsync<StationTask>($"api/v1/tasks/{id}", ApiJson.Options);
                (await http.PostAsJsonAsync($"api/v1/tasks/{id}/{action}", new TaskCommand(task!.Version, 1), ApiJson.Options)).EnsureSuccessStatusCode();
            }
        }
    }

    private static Rect Box(Visual window, Visual control) =>
        new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(window)!.Value);

    private static T Named<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => AutomationProperties.GetName(c) == name && c.IsEffectivelyVisible);
}
