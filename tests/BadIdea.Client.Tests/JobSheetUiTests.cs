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
/// "Print job sheet" on UI-01, UI-07 and UI-08 (UI-11). The tests replace the opener of each client: no PDF program
/// opens, and nothing goes to a printer.
/// </summary>
public sealed class JobSheetUiTests : IDisposable
{
    private const string Print = "Print job sheet";
    private readonly string _folder = Directory.CreateTempSubdirectory("badidea-sheets-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>
    /// Done-when and gate of #12: a person prints job 1006 from the Master Job Queue. The sheet comes from the server
    /// data at the moment of the click, not from the data on the screen.
    /// </summary>
    [Fact]
    public Task The_Master_Job_Queue_prints_job_1006_with_the_server_data_of_the_moment() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, page) = await OpenMasterAsync(server, 1024, 700);
        var opened = NoProgram(model);
        await SelectAsync(page, 1006);
        Assert.Equal("Customer1, Inc", page.Job!.Customer);

        // A change that sends no event: the screen still shows the old customer and priority.
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={server.DatabasePath}"))
        {
            db.Open();
            using var change = db.CreateCommand();
            change.CommandText = "UPDATE job SET customer = 'Customer of the moment', priority = 3 WHERE job_id = 1006";
            Assert.Equal(1, change.ExecuteNonQuery());
        }
        Assert.Equal(("Customer1, Inc", 1), (page.Job.Customer, page.Job.Priority));

        UiSession.Click(window, Button(View<MasterJobQueueView>(window), Print));
        await UiSession.WaitForAsync(() => opened.Count == 1 && page.Message is not null, "the sheet of job 1006");
        var sheet = model.Printer.LastSheet!;
        Assert.Equal((1006, "Customer of the moment", 3), (sheet.JobId, sheet.Customer, sheet.Priority));
        Assert.Equal("Customer1, Inc", page.Job.Customer); // the screen did not change
        Assert.Contains("Customer of the moment", model.Printer.LastDocument!.Pages[0].Texts);
        Assert.Single(model.Printer.LastDocument.Pages);
        Assert.False(page.IsMessageRefusal, page.Message);
        Assert.Equal($"The job sheet of job 1006 (1 page) is open in the PDF program. Print it from there. File: {opened[0]}", page.Message);
        Assert.True(File.Exists(opened[0]));
        window.Close();
    });

    /// <summary>
    /// Gate of #12: "Print job sheet" fits in the title row of Job Detail on UI-01, UI-07 and UI-08 at 1024x700 and at
    /// full screen: it adds no height (no dead space), covers no title, and nothing on the page is cut off.
    /// </summary>
    [Theory]
    [InlineData(1024, 700)]
    [InlineData(1920, 1080)]
    public Task The_print_buttons_fit_in_Job_Detail_at_each_size(int width, int height) => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, master) = await OpenMasterAsync(server, width, height);
        await SelectAsync(master, 1006);
        AssertPrintButton(window, View<MasterJobQueueView>(window));

        model.OpenPage(PageKeys.LaserQueue);
        var laser = (LaserQueuePage)model.GetPage(PageKeys.LaserQueue);
        await UiSession.WaitForAsync(() => laser.Job is not null && laser.Header.Job is not null, "the laser queue");
        AssertPrintButton(window, View<LaserQueueView>(window));

        var weld = await OpenStationAsync(model, Stations.Weld);
        await SelectAsync(weld, 1006, "BRENT2");
        AssertPrintButton(window, View<StationQueueView>(window));
        window.Close();
    });

    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>The PDF files go to the test folder, and no program opens them. The list has the opened files.</summary>
    private List<string> NoProgram(MainViewModel model)
    {
        var opened = new List<string>();
        model.Printer.Folder = _folder;
        model.Printer.Open = path => { opened.Add(path); return Task.FromResult(true); };
        return opened;
    }

    private static async Task<(MainWindow Window, MainViewModel Model, MasterJobQueuePage Page)> OpenMasterAsync(TestServer server, int width, int height)
    {
        var model = new MainViewModel(new ClientSettings { ServerAddress = server.Address.ToString(), IsSaved = true });
        var window = new MainWindow { DataContext = model, Width = width, Height = height };
        ToolTip.SetServiceEnabled(window, false); // the test mouse moves and clicks at once; an open tooltip can take a click
        window.Show();
        model.Start();
        var page = Assert.IsType<MasterJobQueuePage>(model.CurrentPage);
        await UiSession.WaitForAsync(() => model.IsConnected && page.Jobs.Items.Count > 0 && page.Status.Choices.Count > 0, "the Master Job Queue");
        UiSession.Settle(window);
        return (window, model, page);
    }

    private static async Task<(MainWindow Window, MainViewModel Model, LaserQueuePage Laser)> OpenLaserAsync(TestServer server, int width, int height)
    {
        var opened = await UiSession.OpenAsync(server, width, height);
        ToolTip.SetServiceEnabled(opened.Window, false);
        await UiSession.WaitForAsync(() => opened.Laser.Header.Status.Choices.Count > 0, "the lists of Job Detail");
        return opened;
    }

    private static async Task<StationQueuePage> OpenStationAsync(MainViewModel model, string station)
    {
        model.OpenPage(PageKeys.Queue(Stations.Key(station)));
        var page = (StationQueuePage)model.GetPage(PageKeys.Queue(Stations.Key(station)));
        await UiSession.WaitForAsync(() => page.Queue.Items.Count > 0 && page.Header.Status.Choices.Count > 0, $"the {station} queue");
        return page;
    }

    private static async Task SelectAsync(MasterJobQueuePage page, int jobId)
    {
        page.Jobs.Selected = page.Jobs.Items.Single(r => r.JobId == jobId);
        await UiSession.WaitForAsync(() => page.Job?.JobId == jobId && page.Sheet.CanPrint, $"job {jobId}");
    }

    private static async Task SelectAsync(StationQueuePage page, int jobId, string part)
    {
        page.Queue.Selected = page.Queue.Items.Single(r => r.JobId == jobId && r.ProductId == part);
        await UiSession.WaitForAsync(() => page.TaskDetail is { } t && t.JobId == jobId && t.ProductId == part && page.Header.Job?.JobId == jobId,
            $"{jobId} {part}");
    }

    private static T View<T>(Window window) where T : Control =>
        window.GetLogicalDescendants().OfType<T>().Single(v => v.IsEffectivelyVisible);

    private static Button Button(Control view, string text)
    {
        UiSession.Settle((Window)TopLevel.GetTopLevel(view)!);
        return view.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == text && b.IsEffectivelyVisible);
    }

    /// <summary>
    /// The button is in the title row of its Job Detail panel: above the first field, beside the title, not higher than
    /// the title, enabled. It cuts nothing off: the page has the same cut-offs with and without it (at 1024x700 the
    /// Master Job Queue cuts "In Progress" in its status list already without the button), and it is not cut off itself.
    /// </summary>
    private static void AssertPrintButton(Window window, Control view)
    {
        var button = Button(view, Print);
        Assert.True(button.IsEffectivelyEnabled, "the button is enabled for a shown job");
        var box = LayoutCheck.Box(window, button);
        var panel = button.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("panel"));
        var title = panel.GetVisualDescendants().OfType<TextBlock>().First(t => t.Classes.Contains("title") && t.Text == "Job Detail");
        var firstLabel = panel.GetVisualDescendants().OfType<TextBlock>().First(t => t.Classes.Contains("label") && t.Text == "Job ID");
        var (titleBox, labelBox, panelBox) = (LayoutCheck.Box(window, title), LayoutCheck.Box(window, firstLabel), LayoutCheck.Box(window, panel));
        Assert.True(panelBox.Contains(box), $"the button {box} is outside its panel {panelBox}");
        Assert.False(box.Intersects(titleBox), $"the button {box} covers the title {titleBox}");
        Assert.True(box.Bottom <= labelBox.Top + 0.5, $"the button {box} goes into the fields (Job ID at {labelBox})");
        Assert.True(box.Height <= titleBox.Height + 0.5, $"the button ({box.Height:0.0}) makes the title row higher than the title ({titleBox.Height:0.0})");

        var with = LayoutCheck.CutOff(window, view);
        button.IsVisible = false;
        UiSession.Settle(window);
        var without = LayoutCheck.CutOff(window, view);
        button.IsVisible = true;
        UiSession.Settle(window);
        Assert.Equal(without, with);
        Assert.DoesNotContain(with, problem => problem.Contains(Print) || problem.Contains("Job Detail"));
    }
}
