using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using BadIdea.Client.Pages;
using BadIdea.Client.Records;
using BadIdea.Client.Shared;
using BadIdea.Contracts;

namespace BadIdea.Client.Tests;

/// <summary>UI-06 Cut Sheet Entry in the real window, against a real server, with clicks where a person clicks.</summary>
public class CutSheetEntryTests
{
    private const string Brent3 = "HR11GA-48X120-BRENT3"; // parts BRENT2, KC0016, BRENT, 10002; files for Ventis 2 and Ventis 1 (job 1007)

    [Fact]
    public Task The_navigation_button_opens_the_screen_marks_it_current_and_the_screen_uses_the_shared_parts() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        Assert.NotEqual(5080, server.Address.Port); // a free port, never the port of a running server
        var (window, model, page) = await OpenAsync(server);
        var button = Nav(window, PageKeys.CutSheetEntry);
        Assert.Contains("current", button.Classes);
        Assert.Single(Nav(window).PageButtons, b => b.Classes.Contains("current"));
        Assert.Equal("Bad Idea - Cut Sheet Entry", window.Title);
        Assert.Same(page, model.CurrentPage);

        var view = View(window);
        Assert.IsType<PageFrame>(window.Content); // the frame of all pages
        Assert.Single(view.GetLogicalDescendants().OfType<PageRows>());
        var toolbar = Assert.Single(view.GetLogicalDescendants().OfType<RecordToolbar>());
        Assert.Same(page.Sheets, toolbar.DataContext); // the record toolbar for the main list
        Assert.Equal($"{page.Sheets.Items.Count} found of {page.Sheets.Total}", page.Sheets.FoundText);
        var lists = view.GetLogicalDescendants().OfType<ListBox>().ToList();
        Assert.Equal(["Cut sheets", "Parts on sheet", "Program files"], lists.Select(l => AutomationProperties.GetName(l)));
        Assert.All(lists, l => Assert.True(ListTable.GetFillWidth(l) && l.Classes.Contains("rows"), $"{AutomationProperties.GetName(l)} is a ListTable"));
        Assert.Equal("Cut Sheet\nEntry", Assert.Single(view.GetLogicalDescendants().OfType<FilterBlock>()).Title);
        Assert.Equal("Cut Sheet Image", Assert.Single(view.GetLogicalDescendants().OfType<ImagePanel>()).Title);

        // Back to the laser queue and here again: the same page and view, with the selected sheet.
        Select(page, Brent3);
        await UiSession.WaitForAsync(() => page.Sheet?.CutSheetId == Brent3, "the sheet");
        UiSession.Click(window, Nav(window, PageKeys.LaserQueue));
        Assert.DoesNotContain("current", button.Classes);
        UiSession.Click(window, button);
        Assert.Same(view, View(window));
        Assert.Equal((Brent3, Brent3), (page.Sheets.Selected?.CutSheetId, page.Sheet?.CutSheetId));
        window.Close();
    });

    /// <summary>
    /// The main flow of the issue: a new cut sheet, two parts, a program file for Ventis 1 and an image. A second
    /// client shows the new sheet in its list without a click, and keeps its own selection.
    /// </summary>
    [Fact]
    public Task A_new_sheet_with_two_parts_a_file_for_Ventis_1_and_an_image_shows_in_a_second_client() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (windowA, _, a) = await OpenAsync(server);
        var (windowB, _, b) = await OpenAsync(server);
        var selectedInB = b.Sheets.Selected!.Id;
        var image = TestImage();
        a.ImagePicker = new FakePicker(new PickedImage("sheet.png", image));

        UiSession.Click(windowA, ButtonWithText(windowA, "New Cut Sheet"));
        Assert.True(a.IsNew);
        Field(windowA, "Cut sheet ID").Text = "TEST-48X96-NEW";
        Field(windowA, "Description").Text = "Made by the test";
        Combo(windowA, "Material").SelectedItem = a.Materials.Single(m => m.Id == "Material2");
        Field(windowA, "Notes").Text = "Use the small nozzle";
        UiSession.Click(windowA, Command(windowA, a.SaveCommand));
        await UiSession.WaitForAsync(() => a.Sheet?.CutSheetId == "TEST-48X96-NEW" && !a.IsNew && !a.IsWorking, "the new sheet is saved");
        Assert.False(a.IsMessageRefusal, a.Message);
        Assert.Equal(("Made by the test", "Material2", "Second Material", "Use the small nozzle"),
            (a.Sheet!.Description, a.Sheet.MaterialId, a.Sheet.MaterialDescription, a.Sheet.Notes));
        Assert.Equal("TEST-48X96-NEW", a.Sheets.Selected?.CutSheetId);
        Assert.False(Field(windowA, "Cut sheet ID").IsEffectivelyVisible); // the id cannot change any more

        await AddPartAsync(windowA, a, "BRENT", "4");
        await AddPartAsync(windowA, a, "KC0016", "2");
        Combo(windowA, "Laser of the new program file").SelectedItem = "Ventis 1";
        Assert.Equal("TEST-48X96-NEW-VENTIS1", Field(windowA, "New program file").Text); // the FileMaker name
        UiSession.Click(windowA, ButtonWithText(windowA, "Add File"));
        await UiSession.WaitForAsync(() => a.Files.Count == 1, "the program file");
        UiSession.Click(windowA, ButtonWithText(windowA, "Change Image..."));
        await UiSession.WaitForAsync(() => a.Sheet!.ImageFileId is not null && a.SheetImage.Image is not null, "the image");

        var saved = await new ShopClient(server.Address).CutSheetAsync(a.Sheet!.Id);
        Assert.Equal([("BRENT", 4), ("KC0016", 2)], saved.Parts.Select(p => (p.ProductId, p.Quantity ?? 0)));
        Assert.Equal(("Ventis 1", "TEST-48X96-NEW-VENTIS1"), (saved.Files.Single().LaserId, saved.Files.Single().CutSheetFileId));
        Assert.Equal(image, await new ShopClient(server.Address).FileAsync(saved.ImageFileId!.Value));

        // Client B: no click.
        await UiSession.WaitForAsync(() => b.Sheets.Items.Any(r => r.CutSheetId == "TEST-48X96-NEW" && r.ProductIds.Count == 2), "the new sheet in client B");
        Assert.Equal(selectedInB, b.Sheets.Selected?.Id);
        Assert.Equal(selectedInB, b.Sheet?.Id);
        windowA.Close();
        windowB.Close();
    });

    /// <summary>
    /// T-06-15 on the screen: the same laser twice is refused; removing a part asks first, says that the program
    /// files stay, and they stay. A file that a job uses has no Remove button (allowed_actions).
    /// </summary>
    [Fact]
    public Task T_06_15_a_second_file_for_a_laser_is_refused_and_a_removed_part_asks_first_and_keeps_the_files() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, page) = await OpenAsync(server);
        Select(page, Brent3);
        await UiSession.WaitForAsync(() => page.Sheet?.CutSheetId == Brent3 && page.Files.Count == 2, "the sheet");

        Combo(window, "Laser of the new program file").SelectedItem = "Ventis 1";
        Field(window, "New program file").Text = "SECOND-FILE";
        UiSession.Click(window, ButtonWithText(window, "Add File"));
        await UiSession.WaitForAsync(() => page.Message is not null, "the refusal");
        Assert.True(page.IsMessageRefusal);
        Assert.Equal($"Cut sheet {Brent3} already has a program file for Ventis 1. Change that file instead.", page.StripText);
        Assert.Equal("SECOND-FILE", Field(window, "New program file").Text); // the typed text stays
        Assert.Equal(2, page.Files.Count);

        // The file that job 1007 uses: no Remove button, and the reason instead. The other one (jobs on Ventis 2) neither.
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), b => AutomationProperties.GetName(b) == "Remove the file for Ventis 1" && b.IsEffectivelyVisible);
        Assert.Equal("Job 1007", page.Files.Single(f => f.Data.LaserId == "Ventis 1").UsedText);

        UiSession.Click(window, Named<Button>(window, "Remove BRENT"));
        Assert.Equal($"Remove BRENT from cut sheet {Brent3}? The program files of the sheet stay.", page.StripText);
        Assert.True(page.IsAsking);
        Assert.Equal(4, page.Parts.Count); // nothing removed yet
        UiSession.Click(window, Command(window, page.ConfirmRemoveCommand));
        await UiSession.WaitForAsync(() => page.Parts.Count == 3, "the part is removed");
        Assert.DoesNotContain(page.Parts, p => p.Data.ProductId == "BRENT");
        Assert.Equal(2, page.Files.Count);
        Assert.Equal(2, (await new ShopClient(server.Address).CutSheetAsync(page.Sheet!.Id)).Files.Count);
        Assert.Equal("BRENT is no longer on the sheet. The program files stay.", page.StripText);

        // Keep: the question goes, and nothing is removed.
        UiSession.Click(window, Named<Button>(window, "Remove KC0016"));
        UiSession.Click(window, ButtonWithText(window, "Keep"));
        Assert.False(page.IsAsking);
        Assert.Equal(3, page.Parts.Count);
        window.Close();
    });

    /// <summary>
    /// T-06-17: the same sheet edited in two clients. The first Save wins and shows in the second client without a
    /// click; the second Save gets the conflict message, the typed text stays, and Reload shows the other change.
    /// </summary>
    [Fact]
    public Task T_06_17_the_same_sheet_edited_in_two_clients_gives_a_conflict_message_in_the_second() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (windowA, _, a) = await OpenAsync(server);
        var (windowB, _, b) = await OpenAsync(server);
        Select(a, Brent3);
        Select(b, Brent3);
        await UiSession.WaitForAsync(() => a.Sheet?.CutSheetId == Brent3 && b.Sheet?.CutSheetId == Brent3, "both show the sheet");

        Field(windowB, "Description").Text = "Typed in B";
        Field(windowA, "Description").Text = "Saved by A";
        UiSession.Click(windowA, Command(windowA, a.SaveCommand));
        await UiSession.WaitForAsync(() => a.Sheet?.Description == "Saved by A", "A saved");

        // B gets the change event: its list shows the new text, its selection stays, and its typed text stays.
        await UiSession.WaitForAsync(() => b.Sheets.Items.Single(r => r.CutSheetId == Brent3).Description == "Saved by A", "the list of B");
        await UiSession.WaitForAsync(() => b.Sheet?.Description == "Saved by A", "the sheet data of B");
        Assert.Equal(Brent3, b.Sheets.Selected?.CutSheetId);
        Assert.Equal("Typed in B", Field(windowB, "Description").Text);

        UiSession.Click(windowB, Command(windowB, b.SaveCommand));
        await UiSession.WaitForAsync(() => b.Message is not null, "the answer to B");
        Assert.True(b.IsMessageRefusal);
        Assert.True(b.IsConflict);
        Assert.Equal($"A different client changed cut sheet {Brent3}. Your text stays: Save again to keep it, or Reload.", b.Message);
        Assert.Equal("Typed in B", Field(windowB, "Description").Text);
        Assert.True(ButtonWithText(windowB, "Reload").IsEffectivelyVisible);
        Assert.Equal("Saved by A", (await new ShopClient(server.Address).CutSheetAsync(b.Sheet!.Id)).Description);

        UiSession.Click(windowB, ButtonWithText(windowB, "Reload"));
        await UiSession.WaitForAsync(() => Field(windowB, "Description").Text == "Saved by A", "Reload shows the change of A");
        Assert.False(b.IsDirty);

        // A typed quantity in a row works the same way: the text stays after a stale save, and Save again keeps it.
        var rowA = a.Parts.Single(p => p.Data.ProductId == "BRENT");
        var rowB = b.Parts.Single(p => p.Data.ProductId == "BRENT");
        rowA.QuantityText = "7";
        await rowA.SaveCommand.ExecuteAsync(null);
        await UiSession.WaitForAsync(() => rowB.Data.Quantity == 7, "B gets the quantity of A");
        rowB.QuantityText = "8"; // B types on version 2; A then saves version 3
        rowA.QuantityText = "9";
        await rowA.SaveCommand.ExecuteAsync(null);
        await UiSession.WaitForAsync(() => b.Sheet!.Parts.Single(p => p.ProductId == "BRENT").Quantity == 9, "B reads the change of A");
        Assert.Equal("8", rowB.QuantityText);
        await rowB.SaveCommand.ExecuteAsync(null);
        Assert.True(b.IsMessageRefusal);
        Assert.EndsWith("Your text stays: Save again to keep it, or Undo.", b.Message);
        Assert.Equal("8", rowB.QuantityText);
        await rowB.SaveCommand.ExecuteAsync(null);
        Assert.False(b.IsMessageRefusal, b.Message);
        Assert.Equal(8, (await new ShopClient(server.Address).CutSheetAsync(b.Sheet!.Id)).Parts.Single(p => p.ProductId == "BRENT").Quantity);
        windowA.Close();
        windowB.Close();
    });

    /// <summary>The upload: the system file dialog for PNG and JPEG; a file that the server refuses gives its message.</summary>
    [Fact]
    public Task The_image_button_opens_the_system_file_dialog_and_shows_the_refusal_of_a_large_file() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, page) = await OpenAsync(server);
        Assert.IsType<SystemImagePicker>(page.ImagePicker); // the view gave the dialog of its window
        var filter = Assert.Single(SystemImagePicker.Options.FileTypeFilter!);
        Assert.Equal(["*.png", "*.jpg", "*.jpeg"], filter.Patterns);
        Assert.False(SystemImagePicker.Options.AllowMultiple);
        Assert.Equal(UploadLimits.MaxBytes + 1, (await SystemImagePicker.ReadAsync(new MemoryStream(new byte[UploadLimits.MaxBytes * 2]))).Length);

        Select(page, Brent3);
        await UiSession.WaitForAsync(() => page.Sheet?.CutSheetId == Brent3 && page.SheetImage.Image is not null, "the sheet");
        var before = page.Sheet!.ImageFileId;
        var large = new byte[UploadLimits.MaxBytes + 1];
        large[0] = 0xFF; large[1] = 0xD8; large[2] = 0xFF;
        page.ImagePicker = new FakePicker(new PickedImage("large.jpg", large));
        UiSession.Click(window, ButtonWithText(window, "Change Image..."));
        await UiSession.WaitForAsync(() => page.Message is not null, "the refusal");
        Assert.True(page.IsMessageRefusal);
        Assert.Equal("The image is larger than 20 MB. Choose a smaller image.", page.Message);
        page.ImagePicker = new FakePicker(new PickedImage("drawing.pdf", "%PDF-1.7"u8.ToArray()));
        UiSession.Click(window, ButtonWithText(window, "Change Image..."));
        await UiSession.WaitForAsync(() => page.Message?.Contains("PNG or JPEG") == true, "the refusal of a PDF");
        Assert.Equal(before, (await new ShopClient(server.Address).CutSheetAsync(page.Sheet!.Id)).ImageFileId);

        // While the form has typed text, the image waits: a new image would change the version of the form.
        Field(window, "Description").Text = "typed";
        UiSession.Settle(window);
        Assert.False(ButtonWithText(window, "Change Image...").IsEffectivelyEnabled);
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
        var (window, _, page) = await OpenAsync(server, width, height);
        Select(page, Brent3);
        await UiSession.WaitForAsync(() => page.Sheet?.CutSheetId == Brent3 && page.SheetImage.Image is not null && page.Files.Count == 2, "the sheet");
        // The longest strip: a conflict message with its Reload button.
        page.Message = $"A different client changed cut sheet {Brent3}. Your text stays: Save again to keep it, or Reload.";
        page.IsMessageRefusal = true;
        page.IsConflict = true;
        UiSession.Settle(window);
        Assert.Equal(new Size(width, height), window.ClientSize);
        var view = View(window);
        Assert.Empty(Layout.CutOff(window, view));

        // A long text in a box of a list row may scroll inside its box, as the rows of a list may scroll.
        foreach (var scroll in view.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible && s.TemplatedParent is not ListBox
                     && s.FindAncestorOfType<ListBoxItem>() is null))
            Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5 && scroll.Extent.Width <= scroll.Viewport.Width + 0.5,
                $"The panels scroll: extent {scroll.Extent}, viewport {scroll.Viewport}.");

        var sheets = Named<ListBox>(window, "Cut sheets");
        var row = sheets.GetRealizedContainers().First().Bounds.Height;
        Assert.True(sheets.Bounds.Height >= 4 * row, $"The sheet list shows {sheets.Bounds.Height / row:0.0} rows; at least 4 must show.");
        var parts = Named<ListBox>(window, "Parts on sheet");
        Assert.True(parts.Bounds.Height >= 2 * row, $"The part list shows {parts.Bounds.Height / row:0.0} rows; at least 2 must show.");
        var files = Named<ListBox>(window, "Program files");
        Assert.True(files.Bounds.Height >= 2 * row - 1, "Both program files show.");

        var panels = view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("panel")).Select(b => Layout.Box(window, b)).ToList();
        Assert.InRange(width - Layout.Box(window, sheets).Right, 0, Layout.MaxGap);
        Assert.InRange(width - panels.Max(p => p.Right), 0, Layout.MaxGap);
        Assert.InRange(height - panels.Max(p => p.Bottom), 0, Layout.MaxGap);
        Assert.InRange(panels.Min(p => p.Left), 0, Layout.MaxGap);
        var image = view.GetVisualDescendants().OfType<ImagePanel>().Single().GetVisualDescendants().OfType<Image>().Single();
        var frame = (Control)image.GetVisualParent()!;
        Assert.True(image.Bounds.Width >= frame.Bounds.Width - 20 || image.Bounds.Height >= frame.Bounds.Height - 20,
            $"The image is {image.Bounds.Size} in a frame of {frame.Bounds.Size}.");
        window.Close();
    });

    // -----------------------------------------------------------------------------------------------------------------

    /// <summary>A connected main window, with Cut Sheet Entry opened by a click on its navigation button.</summary>
    private static async Task<(MainWindow Window, MainViewModel Model, CutSheetEntryPage Page)> OpenAsync(TestServer server, int width = 1400, int height = 860)
    {
        var (window, model, _) = await UiSession.OpenAsync(server, width, height);
        UiSession.Click(window, Nav(window, PageKeys.CutSheetEntry));
        var page = Assert.IsType<CutSheetEntryPage>(model.CurrentPage);
        await UiSession.WaitForAsync(() => page.Sheets.Items.Count > 0 && page.Sheet is not null && page.Materials.Count > 0, "Cut Sheet Entry with its first sheet");
        UiSession.Settle(window);
        return (window, model, page);
    }

    private static async Task AddPartAsync(Window window, CutSheetEntryPage page, string product, string quantity)
    {
        var count = page.Parts.Count;
        Field(window, "Quantity of the new part").Text = quantity;
        Combo(window, "Product to add").SelectedItem = page.Products.Single(p => p.Id == product);
        UiSession.Click(window, ButtonWithText(window, "Add Part"));
        await UiSession.WaitForAsync(() => page.Parts.Count == count + 1, $"the part {product}");
        Assert.False(page.IsMessageRefusal, page.Message);
    }

    private static void Select(CutSheetEntryPage page, string cutSheetId) =>
        page.Sheets.Selected = page.Sheets.Items.Single(r => r.CutSheetId == cutSheetId);

    private static NavigationBar Nav(Window window) => window.GetLogicalDescendants().OfType<NavigationBar>().Single();

    private static Button Nav(Window window, string key) => Nav(window).PageButtons.Single(b => (string)b.CommandParameter! == key);

    private static CutSheetEntryView View(Window window) => window.GetVisualDescendants().OfType<CutSheetEntryView>().Single();

    private static T Named<T>(Window window, string name) where T : Control =>
        View(window).GetVisualDescendants().OfType<T>().Single(c => AutomationProperties.GetName(c) == name);

    private static TextBox Field(Window window, string name) => Named<TextBox>(window, name);

    private static ComboBox Combo(Window window, string name) => Named<ComboBox>(window, name);

    private static Button ButtonWithText(Window window, string text) =>
        View(window).GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == text && b.FindAncestorOfType<ListBoxItem>() is null);

    private static Button Command(Window window, System.Windows.Input.ICommand command) =>
        View(window).GetVisualDescendants().OfType<Button>().Single(b => b.Command == command);

    private static byte[] TestImage() => Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private sealed class FakePicker(PickedImage image) : IImagePicker
    {
        public Task<PickedImage?> PickAsync() => Task.FromResult<PickedImage?>(image);
    }

    /// <summary>The measures of LayoutTests (G10), for this page: what is cut off, and the box of a control in the window.</summary>
    private static class Layout
    {
        public const double MaxGap = 32;

        public static Rect Box(Visual window, Visual control) =>
            new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(window)!.Value);

        public static List<string> CutOff(Window window, Control root)
        {
            var problems = new List<string>();
            var shown = new Rect(window.ClientSize);
            foreach (var control in root.GetVisualDescendants().OfType<Control>())
            {
                if (!control.IsEffectivelyVisible || control.Bounds.Width <= 0 || control.Bounds.Height <= 0) continue;
                if (control is not (TextBlock or Button or TextBox or ComboBox or CheckBox or Image) && !control.Classes.Contains("field")) continue;
                if (control.FindAncestorOfType<ListBoxItem>() is not null || control.FindAncestorOfType<ScrollBar>() is not null) continue;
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
}
