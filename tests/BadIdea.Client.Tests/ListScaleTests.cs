using System.Diagnostics;
using System.Net.Http.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using BadIdea.Client.Pages;
using BadIdea.Contracts;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace BadIdea.Client.Tests;

/// <summary>
/// #13: "The lists are usable with 1,000 jobs." Until then the largest list had 11 rows. The server has the large data
/// set of the reset command (<c>reset --jobs 1000</c>); the client shows each long list at the smallest window size.
/// </summary>
public class ListScaleTests(ITestOutputHelper output)
{
    /// <summary>The longest time that a list may take to show, select or find. A person waits this long, no more.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(3);

    /// <summary>A list draws only the rows that it shows, not one control for each of the 1,000 jobs.</summary>
    private const int MostRowControls = 80;

    [Fact]
    public Task The_lists_show_select_and_find_quickly_with_1000_jobs() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        await Task.Run(async () =>
        {
            await using var db = new ShopDb(new DbContextOptionsBuilder<ShopDb>().UseSqlite($"Data Source={server.DatabasePath}").Options);
            await LargeData.AddJobsAsync(db, 1000, DateOnly.FromDateTime(DateTime.Now)); // the shop day of the test server: its local zone
        });
        using var http = new HttpClient { BaseAddress = server.Address };
        var laserCount = (await http.GetFromJsonAsync<List<LaserQueueRow>>("/api/v1/laser-queue", ApiJson.Options))!.Count;
        var weldCount = (await http.GetFromJsonAsync<List<StationQueueRow>>("/api/v1/stations/Weld/queue", ApiJson.Options))!.Count;
        Assert.True(laserCount >= 200 && weldCount >= 50, $"The data set has long queues ({laserCount} laser, {weldCount} weld).");

        var model = new MainViewModel(new ClientSettings { ServerAddress = server.Address.ToString(), IsSaved = true });
        var window = new MainWindow { DataContext = model, Width = 1024, Height = 700 };
        window.Show();
        model.Start();
        var master = (MasterJobQueuePage)model.GetPage(PageKeys.MasterJobQueue);
        await UiSession.WaitForAsync(() => model.IsConnected && master.Jobs.Items.Count > 0, "the Master Job Queue");

        // Master Job Queue, all statuses: the 1,000 jobs, the last one selected with its detail, and a quick find.
        await MeasureAsync("Master Job Queue: show 1,000 jobs", () => master.AnyStatus = true, () => master.Jobs.Items.Count == 1000);
        AssertDrawsOnlyVisibleRows(window, "Jobs", 1000);
        var last = master.Jobs.Items[^1];
        await MeasureAsync("Master Job Queue: go to the last job and show it", () => master.Jobs.LastCommand.Execute(null),
            () => master.Job?.JobId == last.JobId);
        AssertSelectedRowIsVisible(window, "Jobs", last);
        await MeasureAsync("Master Job Queue: quick find one job of 1,000", () => master.Jobs.QuickFind = "Generated job 977",
            () => master.Jobs.Found == 1);
        master.Jobs.QuickFind = "";

        // Job Entry, all statuses.
        var entry = (JobEntryPage)model.GetPage(PageKeys.JobEntry);
        model.OpenPage(PageKeys.JobEntry);
        await MeasureAsync("Job Entry: show 1,000 jobs", () => entry.AnyStatus = true, () => entry.Jobs.Items.Count == 1000);
        AssertDrawsOnlyVisibleRows(window, "Jobs", 1000);

        // The laser queue and a station queue, in their default filters.
        var laser = (LaserQueuePage)model.GetPage(PageKeys.LaserQueue);
        await MeasureAsync($"Laser Queue: show {laserCount} jobs", () => model.OpenPage(PageKeys.LaserQueue), () => laser.Queue.Items.Count == laserCount);
        AssertDrawsOnlyVisibleRows(window, "Laser queue", laserCount);

        var weld = (StationQueuePage)model.GetPage(PageKeys.Queue("weld"));
        await MeasureAsync($"Weld Queue: show {weldCount} lines", () => model.OpenPage(PageKeys.Queue("weld")), () => weld.Queue.Items.Count == weldCount);
        AssertDrawsOnlyVisibleRows(window, "Station queue", weldCount);
        var lastLine = weld.Queue.Items[^1];
        await MeasureAsync("Weld Queue: go to the last line", () => weld.Queue.LastCommand.Execute(null), () => weld.Queue.Selected == lastLine);
        AssertSelectedRowIsVisible(window, "Station queue", lastLine);
        window.Close();

        async Task MeasureAsync(string what, Action act, Func<bool> done)
        {
            var clock = Stopwatch.StartNew();
            act();
            await UiSession.WaitForAsync(done, what, seconds: 30);
            UiSession.Settle(window);
            clock.Stop();
            output.WriteLine($"{what}: {clock.ElapsedMilliseconds} ms");
            Assert.True(clock.Elapsed < Limit, $"{what} took {clock.ElapsedMilliseconds} ms, more than {Limit.TotalSeconds} s.");
        }
    });

    private static ListBox List(Window window, string name) =>
        window.GetVisualDescendants().OfType<ListBox>().Single(l => l.IsEffectivelyVisible && AutomationProperties.GetName(l) == name);

    private void AssertDrawsOnlyVisibleRows(Window window, string name, int rows)
    {
        var drawn = List(window, name).GetVisualDescendants().OfType<ListBoxItem>().Count();
        output.WriteLine($"{name}: {drawn} row controls for {rows} rows");
        Assert.InRange(drawn, 1, MostRowControls);
    }

    private static void AssertSelectedRowIsVisible(Window window, string name, object row)
    {
        var list = List(window, name);
        var item = Assert.IsAssignableFrom<Control>(list.ContainerFromItem(row));
        var top = item.TranslatePoint(new Point(0, 0), list)!.Value.Y;
        Assert.InRange(top, 0, list.Bounds.Height - item.Bounds.Height);
    }
}
