using System.Diagnostics;
using System.Net.Http.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using BadIdea.Client.Pages;
using BadIdea.Client.Shared;
using BadIdea.Contracts;

namespace BadIdea.Client.Tests;

using static ScheduleFieldTests;

/// <summary>
/// #11 UI-09 Laser Scheduling and UI-10 Station Scheduling, and the schedule fields of UI-07 and UI-08. In the export,
/// five Brake tasks have the date 2024-04-17 (1006 KC0016, 1008 BRENT2, 1008 KC0016, 1015 BRENT2, 1015 KC0016), and
/// jobs 1006, 1008, 1010 and 1015 are on Ventis 2 on 2024-04-10, all past the laser.
/// </summary>
public class SchedulingTests
{
    private static readonly string[] Screens = ["Laser", .. Stations.All];

    /// <summary>
    /// The navigation gate: Scheduling > Laser, Brake, Weld, Blast, Tap and Finishing open their screens and show which
    /// screen is open. T-06-12: the list of a station screen has the lines of its process, and the filters search them.
    /// </summary>
    [Fact]
    public Task Each_scheduling_button_opens_its_screen_and_the_filters_use_its_process() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await OpenAsync(server);
        var buttons = window.GetLogicalDescendants().OfType<NavigationBar>().Single().PageButtons.ToList();
        var expected = new Dictionary<string, int> { ["Brake"] = 4, ["Weld"] = 9, ["Blast"] = 0, ["Tap"] = 0, ["Finishing"] = 3 };
        foreach (var screen in Screens)
        {
            var button = buttons.Single(b => AutomationProperties.GetName(b) == $"Scheduling, {screen}");
            UiSession.Click(window, button);
            Assert.Equal([button], buttons.Where(b => b.Classes.Contains("current")));
            Assert.Equal($"Bad Idea - {screen} Schedule", model.Title);
            Assert.Equal(PageKeys.Scheduling(screen.ToLowerInvariant()), model.CurrentPageKey);
            if (screen == "Laser")
            {
                var laser = Assert.IsType<LaserSchedulingPage>(model.CurrentPage);
                await UiSession.WaitForAsync(() => laser.Queue.Found > 0 && laser.Day.Resource is not null, "the laser jobs");
                continue;
            }
            var page = Assert.IsType<StationSchedulingPage>(model.CurrentPage);
            await UiSession.WaitForAsync(() => page.Queue.Total == expected[screen] && page.Day.Day is not null, $"the {screen} lines");
            Assert.All(page.Queue.Items, r => Assert.Equal(screen, r.Task));
            Assert.Equal($"{screen} Date", page.Queue.Columns[7].Name);
            Assert.Equal($"{screen} Schedule", page.Day.Title);
            UiSession.Settle(window);
            Assert.Contains(View<StationSchedulingView>(window).GetLogicalDescendants().OfType<TextBlock>(),
                t => t.Text == $"{screen} Details" && t.IsEffectivelyVisible);
        }

        // T-06-12 on Weld and Brake: the job and product filters keep the lines of the process only.
        var weld = await OpenStationAsync(model, Stations.Weld);
        weld.FilterJobId = "1015";
        Assert.Equal(["KC0015", "KC0017"], weld.Queue.Items.Select(r => r.ProductId));
        weld.FilterJobId = "";
        weld.FilterProduct = "kc0017";
        Assert.All(weld.Queue.Items, r => Assert.Equal(("KC0017", Stations.Weld), (r.ProductId, r.Task)));
        weld.ResetCommand.Execute(null);
        Assert.Equal(9, weld.Queue.Found);
        var brake = await OpenStationAsync(model, Stations.Brake);
        brake.FilterProduct = "BRENT2";
        Assert.Equal([1014, 1015], brake.Queue.Items.Select(r => r.JobId).Order());
        window.Close();
    });

    /// <summary>
    /// The gate of the shared parts: page frame and rows, the record toolbar, the filter block, Job Detail, the one day
    /// panel of both screens, and each list a ListTable. Previous day and Next day have names for a screen reader.
    /// </summary>
    [Fact]
    public Task Both_screens_use_the_shared_parts_and_one_day_panel() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await OpenAsync(server);
        var laser = await OpenLaserAsync(model);
        await SelectJobAsync(laser, 1018);
        UiSession.Settle(window);
        AssertSharedParts(window, View<LaserSchedulingView>(window), laser.Queue, laser.Header, laser.Day,
            ["Day schedule", "Items on order", "Laser jobs"]);

        var brake = await OpenStationAsync(model, Stations.Brake);
        await SelectTaskAsync(brake, 1015, "BRENT2");
        UiSession.Settle(window);
        AssertSharedParts(window, View<StationSchedulingView>(window), brake.Queue, brake.Header, brake.Day,
            ["Day schedule", "Items on order", "Station lines"]);
        window.Close();
    });

    /// <summary>
    /// The flow of the issue: Scheduling > Brake, go to April 17, 2024, see the five tasks of the export, give a task a
    /// new date, and the list and the total change in a second client.
    /// </summary>
    [Fact]
    public Task A_new_task_date_changes_the_day_in_a_second_client() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (windowA, modelA, _) = await OpenAsync(server);
        var (windowB, modelB, _) = await OpenAsync(server);
        var brakeB = await OpenStationAsync(modelB, Stations.Brake);
        brakeB.Day.Date = new DateOnly(2024, 4, 17);

        UiSession.Click(windowA, windowA.GetLogicalDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "Scheduling, Brake"));
        var brake = (StationSchedulingPage)modelA.CurrentPage!;
        await UiSession.WaitForAsync(() => brake.Day.Day is not null, "the Brake day");
        var view = View<StationSchedulingView>(windowA);
        view.GetLogicalDescendants().OfType<CalendarDatePicker>().Single().SelectedDate = new DateTime(2024, 4, 16);
        UiSession.Click(windowA, Named<Button>(view, "Next day"));
        await UiSession.WaitForAsync(() => brake.Day.Day?.Date == new DateOnly(2024, 4, 17), "April 17, 2024");
        UiSession.Settle(windowA);
        Assert.Equal(["1006 KC0016", "1008 BRENT2", "1008 KC0016", "1015 BRENT2", "1015 KC0016"], brake.Day.Rows.Select(r => $"{r.Item.JobId} {r.Second}"));
        Assert.Equal($"Total Time for {Format.DateText(new DateOnly(2024, 4, 17))}", brake.Day.TotalLabel);
        Assert.Contains(view.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == brake.Day.TotalLabel && t.IsEffectivelyVisible);
        var before = brake.Day.Day!.TotalSeconds;
        await UiSession.WaitForAsync(() => brakeB.Day.Day?.Items.Count == 5, "client B on April 17");
        // Client B selects a row of the day: its line shows, and the selection stays through the update below.
        brakeB.Day.Selected = brakeB.Day.Rows.Single(r => r.Item.JobId == 1008 && r.Second == "KC0016");
        await UiSession.WaitForAsync(() => brakeB.TaskDetail is { JobId: 1008, ProductId: "KC0016" }, "client B shows 1008 KC0016");

        // A row of the day selects its line; its date moves to April 18 through the Brake Date box.
        var list = Named<ListBox>(view, "Day schedule");
        UiSession.Click(windowA, list.ContainerFromIndex(3)!);
        await UiSession.WaitForAsync(() => brake.TaskDetail is { JobId: 1015, ProductId: "BRENT2" } && brake.Date.CanEdit, "1015 BRENT2 from the day list");
        Assert.Equal(198.0, brake.TaskDetail!.EstimatedSeconds); // 33 s x 6 (#10)
        var clock = Stopwatch.StartNew();
        await CommitAsync(windowA, Named<TextBox>(view, "Brake Date"), Format.DateText(new DateOnly(2024, 4, 18)));
        await UiSession.WaitForAsync(() => brake.Day.Day?.Items.Count == 4, "the day without the task");
        Assert.False(brake.Date.IsMessageRefusal, brake.Date.Message);
        Assert.Equal(before - 198, brake.Day.Day!.TotalSeconds);
        Assert.Equal(new DateOnly(2024, 4, 18), brake.Queue.Items.Single(r => r.JobId == 1015 && r.ProductId == "BRENT2").ScheduleDate);

        await UiSession.WaitForAsync(() => brakeB.Day.Day?.Items.Count == 4 && brakeB.Day.Day.TotalSeconds == before - 198, "client B: the new day and total");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"Client B changed after {clock.Elapsed.TotalSeconds:0.0} s.");
        Assert.Equal(new DateOnly(2024, 4, 18), brakeB.Queue.Items.Single(r => r.JobId == 1015 && r.ProductId == "BRENT2").ScheduleDate);
        Assert.Equal((1008, "KC0016"), (brakeB.Day.Selected?.Item.JobId, brakeB.Day.Selected?.Second));
        Assert.Equal((1008, "KC0016"), (brakeB.TaskDetail?.JobId, brakeB.TaskDetail?.ProductId));
        windowA.Close();
        windowB.Close();
    });

    /// <summary>
    /// T-06-13 (OD-06-08): the day list and the total label use the same day and laser. Completed jobs stay in the list.
    /// A job past the laser has no laser or date edit; job 1018 gets a laser date and comes into the day.
    /// </summary>
    [Fact]
    public Task The_laser_day_and_the_laser_date_of_a_job() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await OpenAsync(server);
        var laser = await OpenLaserAsync(model);
        var view = View<LaserSchedulingView>(window);
        Named<ComboBox>(view, "Schedule laser").SelectedItem = "Ventis 2";
        laser.Day.Date = new DateOnly(2024, 4, 10);
        await UiSession.WaitForAsync(() => laser.Day.Day is { Resource: "Ventis 2" } day && day.Date == new DateOnly(2024, 4, 10), "Ventis 2 on April 10");
        UiSession.Settle(window);
        Assert.Equal([1006, 1008, 1010, 1015], laser.Day.Rows.Select(r => r.Item.JobId));
        Assert.All(laser.Day.Rows, r => Assert.Equal(TaskStates.Completed, r.Second));
        Assert.Equal($"Total Time for {Format.DateText(new DateOnly(2024, 4, 10))} for Ventis 2", laser.Day.TotalLabel);
        Assert.Contains(view.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == laser.Day.TotalLabel && t.IsEffectivelyVisible);

        // A completed job from the day list: shown, but its laser and date cannot change.
        UiSession.Click(window, Named<ListBox>(view, "Day schedule").ContainerFromIndex(0)!);
        await UiSession.WaitForAsync(() => laser.Job?.JobId == 1006 && laser.Schedule.Job?.JobId == 1006, "job 1006 from the day list");
        UiSession.Settle(window);
        Assert.False(Named<ComboBox>(view, "Laser").IsEffectivelyEnabled);
        Assert.False(Named<TextBox>(view, "Laser date").IsEffectivelyEnabled);

        // Job 1018 is at the laser: the laser list has the lasers with a program file, and a new date saves.
        await SelectJobAsync(laser, 1018);
        UiSession.Settle(window);
        Assert.True(Named<ComboBox>(view, "Laser").IsEffectivelyEnabled);
        Assert.Contains(laser.Job!.LaserId!, laser.Schedule.LaserChoices);
        laser.Day.Resource = laser.Job.LaserId;
        await CommitAsync(window, Named<TextBox>(view, "Laser date"), Format.DateText(new DateOnly(2024, 4, 10)));
        await UiSession.WaitForAsync(() => laser.Job?.LaserScheduleDate == new DateOnly(2024, 4, 10)
            && laser.Day.Day?.Items.Any(i => i.JobId == 1018) == true, "1018 on April 10");
        Assert.False(laser.Schedule.IsMessageRefusal, laser.Schedule.Message);

        // An empty day: "Nothing scheduled on" with the date and the laser.
        laser.Day.Date = new DateOnly(2030, 1, 7);
        await UiSession.WaitForAsync(() => laser.Day.Day?.Date == new DateOnly(2030, 1, 7), "an empty day");
        UiSession.Settle(window);
        Assert.Equal($"Nothing scheduled on {Format.DateText(new DateOnly(2030, 1, 7))} for {laser.Day.Resource}.", Named<TextBlock>(view, "Empty day").Text);
        Assert.True(Named<TextBlock>(view, "Empty day").IsEffectivelyVisible);
        window.Close();
    });

    /// <summary>
    /// T-06-06 and T-07-30 for each of the six screens: a day of 7:59 shows normal; a day of exactly 8:00 shows dark red
    /// with bold white text and "over 8 h", and a screen reader hears "over 8 hours".
    /// </summary>
    [Fact]
    public Task A_total_of_8_00_is_dark_red_with_over_8_h_and_7_59_is_normal() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var day = new DateOnly(2030, 1, 7);
        // Work for the empty Blast and Tap queues: 1006 BRENT2 goes from Weld to Blast; 1014 BRENT2 from Brake to Tap.
        await PassAsync(server, "weld", 1006, "BRENT2");
        foreach (var station in new[] { "brake", "weld", "blast" }) await PassAsync(server, station, 1014, "BRENT2");
        var (window, model, _) = await OpenAsync(server);
        foreach (var screen in Screens)
        {
            Pages.Page page;
            DaySchedule schedule;
            Func<int, Task> setTotal;
            if (screen == "Laser")
            {
                var laser = await OpenLaserAsync(model);
                await SelectJobAsync(laser, 1018);
                var job = laser.Job!;
                laser.Day.Resource = job.LaserId;
                await SqlAsync(server, $"UPDATE job SET laser_schedule_date = '{day:yyyy-MM-dd}', quantity_ordered = 1 WHERE job_id = 1018");
                setTotal = seconds => SqlAsync(server,
                    $"DELETE FROM laser_task_times WHERE cut_sheet_id = '{job.CutSheetId}'; " +
                    "INSERT INTO laser_task_times (job_id, time_start, time_stop, laser_id, cut_sheet_id, cut_sheet_file_id, row_version, created_at, updated_at) " +
                    $"VALUES (1006, '2024-01-01 08:00:00', '{new DateTime(2024, 1, 1, 8, 0, 0).AddSeconds(seconds):yyyy-MM-dd HH:mm:ss}', '{job.LaserId}', " +
                    $"'{job.CutSheetId}', '{job.CutSheetFileId}', 1, '2024-01-01 08:00:00', '2024-01-01 08:00:00')");
                (page, schedule) = (laser, laser.Day);
            }
            else
            {
                var station = await OpenStationAsync(model, screen);
                var row = station.Queue.Items.First();
                await SqlAsync(server, $"UPDATE sub_job_task SET schedule_date = '{day:yyyy-MM-dd}' WHERE id = {row.TaskId}; " +
                    $"UPDATE sub_job SET part_quantity = 6 WHERE job_id = {row.JobId} AND product_id = '{row.ProductId}'");
                setTotal = seconds => SqlAsync(server,
                    $"DELETE FROM task_times WHERE product_id = '{row.ProductId}' AND process_id = '{screen}'; " +
                    "INSERT INTO task_times (job_id, process_id, product_id, time_start, time_stop, quantity, row_version, created_at, updated_at) " +
                    $"VALUES ({row.JobId}, '{screen}', '{row.ProductId}', '2024-01-01 08:00:00', " +
                    $"'{new DateTime(2024, 1, 1, 8, 0, 0).AddSeconds(seconds):yyyy-MM-dd HH:mm:ss}', 6, 1, '2024-01-01 08:00:00', '2024-01-01 08:00:00')");
                (page, schedule) = (station, station.Day);
            }
            schedule.Date = day;
            foreach (var (seconds, full) in new[] { (7 * 3600 + 59 * 60, false), (8 * 3600, true) })
            {
                await setTotal(seconds);
                await page.RefreshAsync(model.Client!);
                await UiSession.WaitForAsync(() => schedule.Day is { } d && d.Date == day && d.TotalSeconds == seconds, $"{screen}: the total {seconds} s");
                UiSession.Settle(window);
                var panel = window.GetLogicalDescendants().OfType<DayPanel>().Single(p => p.IsEffectivelyVisible);
                var total = panel.GetLogicalDescendants().OfType<Border>().Single(b => b.Name == "TotalBox");
                var text = Named<TextBlock>(panel, "Day total");
                Assert.Equal(full ? "8:00:00" : "7:59:00", text.Text);
                Assert.Equal(full, total.Classes.Contains("full"));
                Assert.Equal(full, Named<TextBlock>(panel, "Full day").IsEffectivelyVisible);
                Assert.Equal(full ? Color.Parse("#A40800") : Colors.White, ((ISolidColorBrush)total.Background!).Color);
                Assert.Equal(full ? Colors.White : Colors.Black, ((ISolidColorBrush)text.Foreground!).Color);
                Assert.Equal(full ? FontWeight.Bold : FontWeight.Normal, text.FontWeight);
                Assert.Equal(full, AutomationProperties.GetName(total)!.EndsWith(", over 8 hours"));
            }
        }
        window.Close();
    });

    /// <summary>
    /// The version gate on both screens: an old version gives the conflict message, the typed date stays, and the next
    /// save works with the version of now.
    /// </summary>
    [Fact]
    public Task An_old_version_keeps_the_typed_date() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await OpenAsync(server);
        var brake = await OpenStationAsync(model, Stations.Brake);
        await SelectTaskAsync(brake, 1015, "BRENT2");
        await brake.RefreshAsync(model.Client!); // no refresh still runs that could read the new version
        var box = Named<TextBox>(View<StationSchedulingView>(window), "Brake Date");
        var typed = Format.DateText(new DateOnly(2024, 4, 19));
        await SqlAsync(server, $"UPDATE sub_job_task SET row_version = row_version + 1 WHERE id = {brake.TaskDetail!.TaskId}");
        await CommitAsync(window, box, typed);
        await UiSession.WaitForAsync(() => brake.Date.IsMessageRefusal && !brake.Date.IsWorking, "the refusal");
        Assert.StartsWith("A different client changed the Brake task of BRENT2 in job 1015.", brake.Date.Message);
        await brake.RefreshAsync(model.Client!);
        UiSession.Settle(window);
        Assert.Equal(typed, box.Text);
        Assert.Equal(new DateOnly(2024, 4, 17), brake.TaskDetail!.ScheduleDate);
        await brake.Date.SaveAsync();
        Assert.False(brake.Date.IsMessageRefusal, brake.Date.Message);
        Assert.Equal(new DateOnly(2024, 4, 19), brake.TaskDetail!.ScheduleDate);

        var laser = await OpenLaserAsync(model);
        await SelectJobAsync(laser, 1018);
        await laser.RefreshAsync(model.Client!);
        var dateBox = Named<TextBox>(View<LaserSchedulingView>(window), "Laser date");
        await SqlAsync(server, "UPDATE job SET row_version = row_version + 1 WHERE job_id = 1018");
        await CommitAsync(window, dateBox, typed);
        await UiSession.WaitForAsync(() => laser.Schedule.IsMessageRefusal && !laser.Schedule.IsWorking, "the refusal");
        Assert.StartsWith("A different client changed job 1018.", laser.Schedule.Message);
        await laser.RefreshAsync(model.Client!);
        UiSession.Settle(window);
        Assert.Equal(typed, dateBox.Text);
        await laser.Schedule.SaveAsync();
        Assert.False(laser.Schedule.IsMessageRefusal, laser.Schedule.Message);
        Assert.Equal(new DateOnly(2024, 4, 19), laser.Job!.LaserScheduleDate);
        window.Close();
    });

    /// <summary>
    /// The window gate: nothing cut off at 1024x700, also with the lost-connection notice; no dead space at 1920x1080 and
    /// 2560x1440.
    /// </summary>
    [Theory]
    [InlineData(1024, 700)]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)]
    public Task Both_screens_fit_the_window(int width, int height) => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await OpenAsync(server, width, height);
        var laser = await OpenLaserAsync(model);
        laser.Day.Resource = "Ventis 2";
        laser.Day.Date = new DateOnly(2024, 4, 10);
        await SelectJobAsync(laser, 1018);
        await UiSession.WaitForAsync(() => laser.Day.Day?.Items.Count == 4, "the laser day");
        AssertFits(window, View<LaserSchedulingView>(window), "Laser", width, height, "Laser jobs");
        foreach (var station in Stations.All.Where(s => s is Stations.Brake or Stations.Weld or Stations.Finishing))
        {
            var page = await OpenStationAsync(model, station);
            page.Day.Date = new DateOnly(2024, 4, 17);
            var row = page.Queue.Items.First();
            await SelectTaskAsync(page, row.JobId, row.ProductId);
            await UiSession.WaitForAsync(() => page.Day.Day?.Date == new DateOnly(2024, 4, 17), $"the {station} day");
            AssertFits(window, View<StationSchedulingView>(window), station, width, height, "Station lines");
        }
        if (width == 1024)
        {
            model.HasConnectionProblem = true; // the lost-connection notice takes its row above the page
            AssertFits(window, View<StationSchedulingView>(window), "Finishing with the notice", width, height, "Station lines");
            model.OpenPage(PageKeys.LaserScheduling);
            AssertFits(window, View<LaserSchedulingView>(window), "Laser with the notice", width, height, "Laser jobs");
        }
        window.Close();
    });

    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The day panels open on the shop's today from the server (#11), not on the day of the client computer. The shop
    /// is in a time zone whose date is not the date here: Kiritimati (UTC+14) and Pago Pago (UTC-11) are always on
    /// different dates, so one of them differs from this computer's date.
    /// </summary>
    [Fact]
    public Task The_day_panels_open_on_the_shop_day_of_the_server() => UiSession.RunAsync(async () =>
    {
        var here = DateOnly.FromDateTime(DateTime.Now);
        var zone = new[] { "Pacific/Kiritimati", "Pacific/Pago_Pago" }
            .First(id => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(id)).DateTime) != here);
        using var server = new TestServer(("Shop:TimeZone", zone));
        var (_, model, _) = await OpenAsync(server);
        var shop = await Task.Run(() => model.Client!.ShopDayAsync());
        Assert.NotEqual(here, shop.Date);

        var laser = await OpenLaserAsync(model);
        await UiSession.WaitForAsync(() => laser.Day.Day is not null, "the laser day");
        Assert.Equal(shop.Date, laser.Day.Date);
        Assert.Equal(shop.Date, laser.Day.Day!.Date);

        model.OpenPage(PageKeys.Scheduling("weld"));
        var weld = (StationSchedulingPage)model.GetPage(PageKeys.Scheduling("weld"));
        await UiSession.WaitForAsync(() => weld.Day.Day is not null, "the Weld day");
        Assert.Equal(shop.Date, weld.Day.Day!.Date);

        // A day that the person picks stays: a refresh does not take the panel back to today.
        laser.Day.NextDayCommand.Execute(null);
        await UiSession.WaitForAsync(() => laser.Day.Day?.Date == shop.Date.AddDays(1), "the next day");
        await laser.RefreshAsync(model.Client!);
        Assert.Equal(shop.Date.AddDays(1), laser.Day.Date);
    });

    private static async Task<(MainWindow Window, MainViewModel Model, LaserQueuePage Laser)> OpenAsync(TestServer server, int width = 1400, int height = 860)
    {
        var opened = await UiSession.OpenAsync(server, width, height);
        ToolTip.SetServiceEnabled(opened.Window, false); // the test mouse moves and clicks at once; an open tooltip can take a click
        return opened;
    }

    private static async Task<LaserSchedulingPage> OpenLaserAsync(MainViewModel model)
    {
        model.OpenPage(PageKeys.LaserScheduling);
        var page = (LaserSchedulingPage)model.GetPage(PageKeys.LaserScheduling);
        await UiSession.WaitForAsync(() => page.Queue.Items.Count > 0 && page.Day.Resource is not null && page.Header.Status.Choices.Count > 0, "Laser Scheduling");
        return page;
    }

    private static async Task<StationSchedulingPage> OpenStationAsync(MainViewModel model, string station)
    {
        var key = PageKeys.Scheduling(Stations.Key(station));
        model.OpenPage(key);
        var page = (StationSchedulingPage)model.GetPage(key);
        await UiSession.WaitForAsync(() => page.Queue.Items.Count > 0 && page.Day.Day is not null && page.Header.Status.Choices.Count > 0, $"{station} Scheduling");
        return page;
    }

    private static async Task SelectJobAsync(LaserSchedulingPage page, int jobId)
    {
        page.Queue.Selected = page.Queue.Items.Single(r => r.JobId == jobId);
        await UiSession.WaitForAsync(() => page.Job?.JobId == jobId && page.Schedule.Job?.JobId == jobId && page.Header.Job?.JobId == jobId, $"job {jobId}");
    }

    private static async Task SelectTaskAsync(StationSchedulingPage page, int jobId, string part)
    {
        page.Queue.Selected = page.Queue.Items.Single(r => r.JobId == jobId && r.ProductId == part);
        await UiSession.WaitForAsync(() => page.TaskDetail is { } t && t.JobId == jobId && t.ProductId == part && page.Header.Job?.JobId == jobId
            && page.Date.Task?.TaskId == t.TaskId, $"{jobId} {part}");
    }

    private static void AssertSharedParts(Window window, Control view, Records.RecordList queue, JobHeaderEditor header, DaySchedule day, string[] lists)
    {
        var parts = view.GetLogicalDescendants().ToList();
        Assert.IsType<PageFrame>(window.Content);
        Assert.Single(parts.OfType<PageRows>());
        Assert.Same(queue, Assert.Single(parts.OfType<Records.RecordToolbar>()).DataContext);
        Assert.Single(parts.OfType<FilterBlock>());
        Assert.Same(header, Assert.Single(parts.OfType<JobDetailPanel>()).DataContext);
        var panel = Assert.Single(parts.OfType<DayPanel>());
        Assert.Same(day, panel.DataContext);
        Assert.Equal("Previous day", AutomationProperties.GetName(panel.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "PreviousDayButton")));
        Assert.Equal("Next day", AutomationProperties.GetName(panel.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "NextDayButton")));
        var visible = parts.OfType<ListBox>().Where(l => l.IsEffectivelyVisible).ToList();
        Assert.Equal(lists, visible.Select(l => AutomationProperties.GetName(l)).Where(n => lists.Contains(n)).Order(StringComparer.Ordinal));
        Assert.All(visible, l => Assert.True(ListTable.GetFillWidth(l), $"{AutomationProperties.GetName(l)} is not a ListTable."));
    }

    private static void AssertFits(Window window, Control view, string screen, int width, int height, string mainList)
    {
        UiSession.Settle(window);
        var cut = LayoutCheck.CutOff(window, view);
        Assert.True(cut.Count == 0, screen + ": " + string.Join("\n", cut));
        foreach (var scroll in view.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible && s.TemplatedParent is not (ListBox or TextBox)))
            Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5 && scroll.Extent.Width <= scroll.Viewport.Width + 0.5,
                $"{screen}: a scroll viewer scrolls: extent {scroll.Extent}, viewport {scroll.Viewport}.");
        var list = Named<ListBox>(view, mainList);
        var row = list.ContainerFromIndex(0)!.Bounds.Height;
        var dayList = Named<ListBox>(view, "Day schedule");
        Assert.True(dayList.Bounds.Height >= row - 0.5, $"{screen}: the day list is {dayList.Bounds.Height:0.0} high; a row needs {row:0.0}.");
        // A row of the day shows its Job ID, due date and estimate in full (the cells of a list are not in CutOff).
        var cells = dayList.ContainerFromIndex(0)!.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Parent is Grid && Grid.GetRow(t) == 0 && Grid.GetColumn(t) is 0 or 2 or 4 && !string.IsNullOrEmpty(t.Text)).ToList();
        Assert.Equal(3, cells.Count);
        foreach (var cell in cells)
            Assert.False(cell.TextLayout.TextLines.Any(l => l.HasCollapsed), $"{screen}: the day list shows \"{cell.Text}\" in {cell.Bounds.Width:0.0}, cut.");
        var total = view.GetLogicalDescendants().OfType<Border>().Single(b => b.Name == "TotalBox");
        Assert.True(LayoutCheck.Box(window, total).Bottom <= window.ClientSize.Height, $"{screen}: the total is below the window.");

        const double maxGap = 32;
        Assert.InRange(width - LayoutCheck.Box(window, list).Right, 0, maxGap);
        var panels = view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("panel") && b.IsEffectivelyVisible)
            .Select(b => LayoutCheck.Box(window, b)).ToList();
        Assert.InRange(width - panels.Max(p => p.Right), 0, maxGap);
        Assert.InRange(height - panels.Max(p => p.Bottom), 0, maxGap);
        if (height >= 1080)
            Assert.True(dayList.Bounds.Height >= 5 * row, $"{screen}: the day list shows {dayList.Bounds.Height / row:0.0} rows; at least 5 must show.");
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
        command.ExecuteNonQuery();
    });
}
