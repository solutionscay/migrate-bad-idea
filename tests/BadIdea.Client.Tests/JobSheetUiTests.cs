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
/// "Print job sheet" on UI-01, UI-07 and UI-08, and the one question after Complete (UI-11, BR-SYS-02, D-13). The
/// tests replace the opener of each client: no PDF program opens, and nothing goes to a printer.
/// </summary>
public sealed class JobSheetUiTests : IDisposable
{
    private const string Print = "Print job sheet", Yes = "Yes, print", No = "No, thanks";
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
    /// T-06-10, T-07-35 and the gates of #12: after a laser Complete, exactly one question in the client that completed
    /// the job, none in the other client; Yes prints one time; No prints nothing. The question fits at 1024x700.
    /// </summary>
    [Fact]
    public Task After_a_laser_Complete_one_question_in_that_client_prints_one_time() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (windowA, modelA, laserA) = await OpenLaserAsync(server, 1024, 700);
        var (windowB, modelB, laserB) = await OpenLaserAsync(server, 1400, 860);
        var opened = NoProgram(modelA);
        var openedB = NoProgram(modelB);
        modelA.SelectedOperator = modelA.Operators.First();
        await SelectAsync(laserA, 1018);
        await SelectAsync(laserB, 1018); // client B shows the same job
        await laserA.StartCommand.ExecuteAsync(null);
        Assert.False(laserA.PrintQuestion.IsAsking); // Start has no question

        var view = View<LaserQueueView>(windowA);
        UiSession.Click(windowA, Button(view, "Complete"));
        UiSession.Click(windowA, Button(view, "Yes, complete"));
        await UiSession.WaitForAsync(() => laserA.PrintQuestion.IsAsking, "the question in client A");
        await UiSession.WaitForAsync(() => laserB.Queue.Items.All(r => r.JobId != 1018), "client B reads the change");
        UiSession.Settle(windowA);
        UiSession.Settle(windowB);
        Assert.Equal("Print the job sheet of job 1018?", laserA.PrintQuestion.Text);
        Assert.Single(Questions(view));
        Assert.False(laserB.PrintQuestion.IsAsking);
        Assert.Empty(Questions(View<LaserQueueView>(windowB)));
        AssertFits(windowA, view, Yes, No);

        UiSession.Click(windowA, Button(view, Yes));
        await UiSession.WaitForAsync(() => opened.Count == 1 && laserA.Message?.StartsWith("The job sheet of job 1018") == true, "the sheet of 1018");
        UiSession.Settle(windowA);
        Assert.False(laserA.PrintQuestion.IsAsking);
        Assert.Empty(Questions(view));
        await Task.Delay(300);
        Assert.Single(opened); // one question, one print
        Assert.Equal(1018, modelA.Printer.LastSheet!.JobId);
        Assert.Empty(openedB);

        // No: the question closes and nothing prints.
        await SelectAsync(laserA, 1021);
        await laserA.StartCommand.ExecuteAsync(null);
        await laserA.CompleteCommand.ExecuteAsync(null);
        Assert.Equal("Print the job sheet of job 1021?", laserA.PrintQuestion.Text);
        UiSession.Click(windowA, Button(view, No));
        Assert.False(laserA.PrintQuestion.IsAsking);
        await Task.Delay(1500); // time for a print that must not come
        Assert.Single(opened);
        Assert.Equal("Job 1021: The laser step is complete.", laserA.Message);
        windowA.Close();
        windowB.Close();
    });

    /// <summary>T-06-10 on a station (UI-08): after Complete, one question for the job of the task; it fits at 1024x700.</summary>
    [Fact]
    public Task After_a_station_Complete_one_question_prints_the_sheet_of_its_job() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await OpenLaserAsync(server, 1024, 700);
        var opened = NoProgram(model);
        model.SelectedOperator = model.Operators.First();
        var finishing = await OpenStationAsync(model, Stations.Finishing);
        await SelectAsync(finishing, 1006, "BRENT");
        await finishing.StartCommand.ExecuteAsync(null);
        Assert.False(finishing.PrintQuestion.IsAsking);

        var view = View<StationQueueView>(window);
        UiSession.Click(window, Button(view, "Complete"));
        UiSession.Click(window, Button(view, "Yes, complete"));
        await UiSession.WaitForAsync(() => finishing.PrintQuestion.IsAsking, "the question");
        UiSession.Settle(window);
        Assert.Equal("Print the job sheet of job 1006?", finishing.PrintQuestion.Text);
        Assert.Single(Questions(view));
        AssertFits(window, view, Yes, No);

        UiSession.Click(window, Button(view, Yes));
        await UiSession.WaitForAsync(() => opened.Count == 1 && finishing.Message?.StartsWith("The job sheet of job 1006") == true, "the sheet of 1006");
        Assert.Equal(1006, model.Printer.LastSheet!.JobId);
        Assert.False(finishing.PrintQuestion.IsAsking);
        // The sheet has the task that was just completed.
        Assert.Equal(TaskStates.Completed, model.Printer.LastSheet.Tasks.Single(t => t.ProcessId == Stations.Finishing).TaskStatusId);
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

    private static async Task SelectAsync(LaserQueuePage laser, int jobId)
    {
        laser.Queue.Selected = laser.Queue.Items.Single(r => r.JobId == jobId);
        await UiSession.WaitForAsync(() => laser.Job?.JobId == jobId && laser.Header.Job?.JobId == jobId, $"job {jobId}");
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

    private static List<TextBlock> Questions(Control view) => view.GetVisualDescendants().OfType<TextBlock>()
        .Where(t => AutomationProperties.GetName(t) == "Print question" && t.IsEffectivelyVisible).ToList();

    /// <summary>The question and its buttons show in full, inside the window, and no panel scrolls.</summary>
    private static void AssertFits(Window window, Control view, params string[] buttons)
    {
        UiSession.Settle(window);
        var cut = LayoutCheck.CutOff(window, view);
        Assert.True(cut.Count == 0, string.Join("\n", cut));
        foreach (var scroll in view.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible && s.TemplatedParent is not (ListBox or TextBox)))
            Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5, $"A scroll viewer scrolls: extent {scroll.Extent}, viewport {scroll.Viewport}.");
        foreach (var text in buttons)
        {
            var box = LayoutCheck.Box(window, Button(view, text));
            Assert.True(box.Bottom <= window.ClientSize.Height && box.Right <= window.ClientSize.Width, $"{text} is outside the window: {box}");
        }
        var question = LayoutCheck.Box(window, Assert.Single(Questions(view)));
        Assert.True(question.Bottom <= window.ClientSize.Height, "the question is below the window");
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
