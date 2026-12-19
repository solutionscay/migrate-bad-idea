using System.Net.Http.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using BadIdea.Client.Pages;
using BadIdea.Client.Records;
using BadIdea.Client.Shared;
using BadIdea.Contracts;

namespace BadIdea.Client.Tests;

/// <summary>Job Entry in the real window against a real server: the page, the main flow, two clients and the layout.</summary>
public class JobEntryTests
{
    private const string SheetBrent1 = "HR11GA-48X120-BRENT1";
    private const string SheetBrent2 = "HR11GA-48X120-BRENT2";
    private const string SheetBrent3 = "HR11GA-48X120-BRENT3";

    [Fact]
    public Task The_Job_Entry_button_opens_the_page_shows_it_is_open_and_the_page_uses_the_shared_parts() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, view, page) = await OpenAsync(server);

        var button = Nav(window, PageKeys.JobEntry);
        Assert.Contains("current", button.Classes);
        Assert.Single(Nav(window).PageButtons, b => b.Classes.Contains("current"));
        Assert.Equal("Bad Idea - Job Entry", window.Title);
        Assert.Same(page, model.CurrentPage);

        // The page frame and its rows, the record toolbar for the job list, ListTable for each list.
        Assert.IsType<PageFrame>(window.Content);
        Assert.Single(view.GetLogicalDescendants().OfType<PageRows>());
        Assert.Same(page.Jobs, Assert.Single(view.GetLogicalDescendants().OfType<RecordToolbar>()).DataContext);
        Assert.Equal("Job Entry", Assert.Single(view.GetLogicalDescendants().OfType<FilterBlock>()).Title);
        Assert.Equal("Cut Sheet Image", Assert.Single(view.GetLogicalDescendants().OfType<ImagePanel>()).Title);
        var lists = view.GetLogicalDescendants().OfType<ListBox>().ToList();
        Assert.Equal(["Job queue lines", "Jobs", "Parts on this cut sheet"], lists.Select(AutomationProperties.GetName).Order());
        Assert.All(lists, list => Assert.True(ListTable.GetFillWidth(list), $"{AutomationProperties.GetName(list)} uses ListTable."));

        // T-07-11 on the screen: the default list, Any status, a status and the job number filter.
        Assert.Equal([1017, 1018, 1019, 1020, 1021, 1022, 1023], page.Jobs.Items.Select(r => r.JobId));
        page.AnyStatus = true;
        await UiSession.WaitForAsync(() => page.Jobs.Items.Count == 17, "all 17 jobs");
        page.AnyStatus = false;
        page.FilterStatus = JobStates.Entry;
        await UiSession.WaitForAsync(() => page.Jobs.Items.Select(r => r.JobId).SequenceEqual([1017]), "the Entry job");
        page.FilterStatus = null;
        Box(view, "Filter by job ID").Text = "102";
        await UiSession.WaitForAsync(() => page.Jobs.Items.Select(r => r.JobId).SequenceEqual([1020, 1021, 1022, 1023]), "jobs 1020 to 1023");
        Box(view, "Filter by job ID").Text = "9999";
        await UiSession.WaitForAsync(() => page.Jobs.EmptyText == "No jobs match.", "no job");
        UiSession.Click(window, view.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Reset"));
        await UiSession.WaitForAsync(() => page.Jobs.Items.Count == 7, "the default list again");
        window.Close();
    });

    /// <summary>
    /// The main flow of the issue, and T-06-02 and T-06-03 on the screen: a person makes a job for BRENT2, quantity 10,
    /// and releases it. A second client with the laser queue open shows it without a click.
    /// </summary>
    [Fact]
    public Task A_person_makes_a_job_for_BRENT2_quantity_10_and_releases_it_and_the_other_client_shows_it() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, view, page) = await OpenAsync(server);
        var (laserWindow, _, laser) = await UiSession.OpenAsync(server);

        // New Job: the next number, Entry, today; the focus goes to Customer.
        UiSession.Click(window, view.GetLogicalDescendants().OfType<Button>().Single(b => b.Content as string == "New Job"));
        await UiSession.WaitForAsync(() => page.Job?.JobId == 1024 && page.Jobs.Selected?.JobId == 1024, "the new job 1024, selected");
        Assert.Equal((JobStates.Entry, DateOnly.FromDateTime(DateTime.Now)), (page.Job!.JobStatusId, page.Job.StartDate));
        var customer = Box(view, "Customer");
        await UiSession.WaitForAsync(() => customer.IsFocused, "the focus in Customer");

        // Customer saves on Enter.
        customer.Text = "Customer9";
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await UiSession.WaitForAsync(() => page.Job?.Customer == "Customer9", "the customer saved");

        // BR-JOB-02: BRENT2 is on 4 sheets, so no sheet is selected, the quantity is 1 and the focus goes to the cut sheet.
        Combo(view, "Product").SelectedItem = page.Products.Single(p => p.ProductId == "BRENT2");
        var sheetBox = Combo(view, "Cut sheet");
        await UiSession.WaitForAsync(() => page.Job?.ProductId == "BRENT2" && sheetBox.IsFocused, "BRENT2 saved and the focus in Cut Sheet");
        Assert.Equal((null, 1, "1"), (page.Job!.CutSheetId, page.Job.QuantityOrdered, page.Quantity));
        Assert.Equal(4, sheetBox.ItemCount);
        Assert.NotNull(page.ProductImage.Image);

        // BR-JOB-04: a laser with a file for BRENT3, then the sheet BRENT2, which has a file for Ventis 1 only.
        sheetBox.SelectedItem = page.Job.CutSheetChoices.Single(c => c.CutSheetId == SheetBrent3);
        await UiSession.WaitForAsync(() => page.Job?.CutSheetId == SheetBrent3, "the cut sheet BRENT3");
        Combo(view, "Laser").SelectedItem = "Ventis 2";
        await UiSession.WaitForAsync(() => page.Job?.LaserId == "Ventis 2", "the laser Ventis 2");
        sheetBox.SelectedItem = page.Job!.CutSheetChoices.Single(c => c.CutSheetId == SheetBrent2);
        await UiSession.WaitForAsync(() => page.Job?.CutSheetId == SheetBrent2, "the cut sheet BRENT2");
        Assert.Null(page.Job!.LaserId);
        Assert.Equal(["Ventis 1"], Combo(view, "Laser").Items.Cast<string>());
        Assert.NotNull(page.CutSheetImage.Image);
        Combo(view, "Laser").SelectedItem = "Ventis 1";
        await UiSession.WaitForAsync(() => page.Job?.LaserId == "Ventis 1", "the laser Ventis 1");

        // The quantity saves when the focus leaves the box.
        var quantity = Box(view, "Order quantity");
        quantity.Focus();
        quantity.Text = "10";
        customer.Focus();
        await UiSession.WaitForAsync(() => page.Job?.QuantityOrdered == 10, "the quantity 10");
        Assert.Equal((3, 4), (page.Job!.PartsPerSheet, page.Job.SheetsNeeded));
        Assert.Null(page.ReleaseNote);
        await UiSession.WaitForAsync(() => page.CanRelease && page.CanAct, "the release permitted and the save done");

        // The release asks first, then makes 4 lines; its button goes.
        var move = view.GetLogicalDescendants().OfType<Button>().Single(b => b.Content as string == "Move To Job Queue");
        UiSession.Click(window, move);
        Assert.True(page.IsConfirmingRelease);
        Assert.False(move.IsVisible);
        Assert.Contains("makes 4 job lines", page.ReleaseQuestion);
        Assert.Empty(page.Job.Lines);
        UiSession.Click(window, view.GetLogicalDescendants().OfType<Button>().Single(b => b.Content as string == "Yes, release"));
        await UiSession.WaitForAsync(() => page.Job?.Lines.Count == 4, "the 4 lines");
        Assert.Equal(JobStates.InQueue, page.Job!.JobStatusId);
        Assert.Equal([("BRENT", 8), ("BRENT2", 12), ("KC0012", 16), ("KC0016", 24)], page.Job.Lines.Select(l => (l.ProductId, l.PartQuantity ?? 0)));
        Assert.False(page.CanRelease);
        Assert.False(move.IsVisible);
        Assert.False(Combo(view, "Product").IsEffectivelyEnabled); // the part cannot change after the release
        Assert.True(customer.IsEffectivelyEnabled);
        Assert.False(page.IsMessageRefusal, page.Message);

        // The other client shows the job in its laser queue, with no click there.
        await UiSession.WaitForAsync(() => laser.Queue.Items.Any(r => r.JobId == 1024 && r.LaserStatus == TaskStates.Ready), "job 1024 in the other client");

        // A second release, called directly, is refused (T-06-02).
        using var http = new HttpClient { BaseAddress = server.Address };
        var again = await http.PostAsJsonAsync("/api/v1/jobs/1024/release", new ReleaseCommand(page.Job.Version), ApiJson.Options);
        Assert.Equal(System.Net.HttpStatusCode.Conflict, again.StatusCode);
        window.Close();
        laserWindow.Close();
    });

    /// <summary>T-06-03, the other half: a product on one sheet only selects that sheet.</summary>
    [Fact]
    public Task A_product_on_one_cut_sheet_selects_it() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, view, page) = await OpenAsync(server);
        Select(page, 1017);
        await UiSession.WaitForAsync(() => page.Job?.JobId == 1017, "job 1017");

        Combo(view, "Product").SelectedItem = page.Products.Single(p => p.ProductId == "KC0015");
        await UiSession.WaitForAsync(() => page.Job?.ProductId == "KC0015", "KC0015 saved");
        Assert.Equal((SheetBrent1, 1), (page.Job!.CutSheetId, page.Job.QuantityOrdered));
        Assert.Equal(SheetBrent1, (Combo(view, "Cut sheet").SelectedItem as CutSheetChoice)?.CutSheetId);
        Assert.False(Combo(view, "Cut sheet").IsFocused);
        Assert.Equal(["Ventis 1", "Ventis 2"], Combo(view, "Laser").Items.Cast<string>());
        window.Close();
    });

    /// <summary>
    /// Live updates: a change in one client shows in the other without a click, and the selection and the typed text
    /// there stay. An old version gives 409 stale_version: the page shows the current job and the typed text stays.
    /// </summary>
    [Fact]
    public Task A_change_in_one_client_shows_in_the_other_and_an_old_version_keeps_the_typed_text() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (windowA, _, viewA, pageA) = await OpenAsync(server);
        var (windowB, _, viewB, pageB) = await OpenAsync(server);
        Select(pageA, 1017);
        Select(pageB, 1017);
        await UiSession.WaitForAsync(() => pageA.Job?.JobId == 1017 && pageB.Job?.JobId == 1017, "job 1017 in both clients");

        // B types a customer and does not save it yet. (No focus: in one test process the two windows share one
        // keyboard, so the focus would move, and the box would save.)
        var customerB = Box(viewB, "Customer");
        customerB.Text = "Typed in B";

        // A saves a description.
        pageA.Description = "Saved in A";
        await pageA.SaveAsync();
        Assert.Equal("Saved in A", pageA.Job?.Description);

        await UiSession.WaitForAsync(() => pageB.Job?.Description == "Saved in A"
            && pageB.Jobs.Items.Single(r => r.JobId == 1017).Description == "Saved in A", "client B shows the description");
        Assert.Equal(1017, pageB.Jobs.Selected?.JobId);
        Assert.Equal("Saved in A", Box(viewB, "Job description").Text);
        Assert.Equal("Typed in B", customerB.Text);

        // A different client changes the job, and B does not learn it (no event): B saves with an old version.
        using (var http = new HttpClient { BaseAddress = server.Address })
        {
            var job = await http.GetFromJsonAsync<JobEntryDetail>("/api/v1/jobs/1017/entry", ApiJson.Options);
            await UiSession.WaitForAsync(() => pageA.Job?.Version == job!.Version && pageB.Job?.Version == job.Version, "both clients read the version");
        }
        await StaleChangeAsync(server, 1017);
        await pageB.SaveAsync(); // what Enter in the box does (the main flow test presses Enter)
        await UiSession.WaitForAsync(() => pageB.Message is not null, "the refusal in B");
        Assert.True(pageB.IsMessageRefusal);
        Assert.Contains("A different client changed job 1017", pageB.Message);
        Assert.Equal("Typed in B", customerB.Text);
        Assert.Equal("Changed meanwhile", pageB.Job!.Description); // the current job from the refusal
        Assert.Equal("Changed meanwhile", Box(viewB, "Job description").Text);

        // Saved again, with the version of now.
        await pageB.SaveAsync();
        await UiSession.WaitForAsync(() => pageB.Job?.Customer == "Typed in B", "the customer saved in B");
        await UiSession.WaitForAsync(() => pageA.Job?.Customer == "Typed in B", "client A shows the customer");
        windowA.Close();
        windowB.Close();
    });

    [Theory]
    [InlineData(1024, 700)]
    [InlineData(1400, 860)]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)]
    public Task Nothing_is_cut_off_and_the_page_fills_the_window(int width, int height) => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        // The tallest state: a job that can be released, with the question of the release and a message.
        using (var http = new HttpClient { BaseAddress = server.Address })
        {
            var created = await http.PostAsJsonAsync("/api/v1/jobs", new JobFields
            {
                Customer = "Customer9", Description = "Layout check", ProductId = "BRENT2", CutSheetId = SheetBrent2, QuantityOrdered = 10,
                LaserId = "Ventis 1", Priority = 2, ShippingId = "UPS", DueDate = new DateOnly(2027, 1, 15),
            }, ApiJson.Options);
            created.EnsureSuccessStatusCode();
        }
        var (window, _, view, page) = await OpenAsync(server, width, height);
        Select(page, 1024);
        await UiSession.WaitForAsync(() => page.Job?.JobId == 1024 && page.CutSheetImage.Image is not null && page.ProductImage.Image is not null,
            "job 1024 with its images");
        page.AskReleaseCommand.Execute(null);
        page.Message = "Job 1024 is new.";
        UiSession.Settle(window);
        Assert.Equal(new Size(width, height), window.ClientSize);
        var cut = LayoutCheck.CutOff(window, view);
        Assert.True(cut.Count == 0, string.Join("\n", cut));

        foreach (var scroll in view.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible && s.TemplatedParent is not ListBox))
            Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 0.5 && scroll.Extent.Height <= scroll.Viewport.Height + 0.5,
                $"A scroll viewer scrolls: extent {scroll.Extent}, viewport {scroll.Viewport}.");

        // No dead space: the list reaches the right side, the panels reach the right side and the bottom.
        var list = view.GetVisualDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == "Jobs");
        Assert.InRange(width - LayoutCheck.Box(window, list).Right, 0, LayoutCheck.MaxGap);
        var rowHeight = list.GetRealizedContainers().First().Bounds.Height; // the list may have scrolled to the selected job
        Assert.True(list.Bounds.Height >= 3 * rowHeight, $"The job list shows {list.Bounds.Height / rowHeight:0.0} rows; at least 3 must show.");
        var parts = view.GetVisualDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == "Parts on this cut sheet");
        Assert.True(parts.Bounds.Height >= 2 * rowHeight, $"The parts list shows {parts.Bounds.Height / rowHeight:0.0} rows; at least 2 must show.");
        var panels = view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("panel")).Select(b => LayoutCheck.Box(window, b)).ToList();
        Assert.InRange(width - panels.Max(p => p.Right), 0, LayoutCheck.MaxGap);
        Assert.InRange(height - panels.Max(p => p.Bottom), 0, LayoutCheck.MaxGap);
        Assert.InRange(panels.Min(p => p.Left), 0, LayoutCheck.MaxGap);

        // The images fill their frames in one direction.
        foreach (var image in view.GetVisualDescendants().OfType<Image>())
        {
            var frame = (Control)image.GetVisualParent()!;
            Assert.True(image.Bounds.Width >= frame.Bounds.Width - 20 || image.Bounds.Height >= frame.Bounds.Height - 20,
                $"{AutomationProperties.GetName(image)} is {image.Bounds.Size} in a frame of {frame.Bounds.Size}.");
        }
        window.Close();
    });

    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>A connected main window with Job Entry open through its navigation button, and the list loaded.</summary>
    private static async Task<(MainWindow Window, MainViewModel Model, JobEntryView View, JobEntryPage Page)> OpenAsync(
        TestServer server, int width = 1400, int height = 860)
    {
        var (window, model, _) = await UiSession.OpenAsync(server, width, height);
        // The test mouse moves and clicks at once, so a tooltip that opened over the last button can take a click.
        ToolTip.SetServiceEnabled(window, false);
        UiSession.Click(window, Nav(window, PageKeys.JobEntry));
        var page = Assert.IsType<JobEntryPage>(model.CurrentPage);
        await UiSession.WaitForAsync(() => page.Jobs.Items.Count > 0 && page.Products.Count > 0 && page.Job is not null, "the job list");
        UiSession.Settle(window);
        var view = window.GetLogicalDescendants().OfType<JobEntryView>().Single();
        return (window, model, view, page);
    }

    private static NavigationBar Nav(Window window) => window.GetLogicalDescendants().OfType<NavigationBar>().Single();

    private static Button Nav(Window window, string key) => Nav(window).PageButtons.Single(b => (string)b.CommandParameter! == key);

    private static TextBox Box(Control view, string name) =>
        view.GetLogicalDescendants().OfType<TextBox>().Single(t => AutomationProperties.GetName(t) == name);

    private static ComboBox Combo(Control view, string name) =>
        view.GetLogicalDescendants().OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == name);

    private static void Select(JobEntryPage page, int jobId) => page.Jobs.Selected = page.Jobs.Items.Single(r => r.JobId == jobId);

    /// <summary>Changes a job in the database without a change event, as a client whose event is lost.</summary>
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

/// <summary>The checks of a page layout: the same measures as LayoutTests of the laser queue.</summary>
public static class LayoutCheck
{
    /// <summary>More empty space than this at the right or the bottom of the page is dead space.</summary>
    public const double MaxGap = 32;

    public static Rect Box(Visual window, Visual control) =>
        new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(window)!.Value);

    /// <summary>The controls of the page that are not shown in full: outside the window, clipped by a parent, or text that does not fit.</summary>
    public static List<string> CutOff(Window window, Control root)
    {
        var problems = new List<string>();
        var shown = new Rect(window.ClientSize);
        foreach (var control in root.GetVisualDescendants().OfType<Control>())
        {
            if (!control.IsEffectivelyVisible || control.Bounds.Width <= 0 || control.Bounds.Height <= 0) continue;
            if (control is not (TextBlock or Button or TextBox or ComboBox or CheckBox or CalendarDatePicker or Image) && !control.Classes.Contains("field")) continue;
            if (control.FindAncestorOfType<ListBoxItem>() is not null) continue; // a row of a list: the list scrolls to it
            if (control.FindAncestorOfType<ScrollBar>() is not null) continue;
            var box = Box(window, control);

            var visible = box.Intersect(shown);
            foreach (var parent in control.GetVisualAncestors().OfType<Visual>())
                if (parent.ClipToBounds && parent != window) visible = visible.Intersect(Box(window, parent));
            if (visible.Width < box.Width - 0.5 || visible.Height < box.Height - 0.5)
                problems.Add($"{Describe(control)} at {box} shows only {visible}");

            if (control is TextBlock { TextTrimming: var trimming, TextWrapping: TextWrapping.NoWrap } text && text.Text is { Length: > 0 }
                && trimming == TextTrimming.None && text.TextLayout.WidthIncludingTrailingWhitespace > text.Bounds.Width + 0.5)
                problems.Add($"{Describe(control)} needs {text.TextLayout.WidthIncludingTrailingWhitespace:0.0} and has {text.Bounds.Width:0.0}");
        }
        return problems;
    }

    private static string Describe(Control control) => control switch
    {
        TextBlock t => $"Text \"{t.Text}\"",
        ContentControl { Content: string s } c => $"{c.GetType().Name} \"{s}\"",
        _ => $"{control.GetType().Name} {control.Name ?? AutomationProperties.GetName(control)}",
    };
}
