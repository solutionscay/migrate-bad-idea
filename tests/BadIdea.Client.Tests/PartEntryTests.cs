using System.Globalization;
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

/// <summary>UI-03 Part Entry and the dialogs UI-04 and UI-05 in the real window, against a real server, with clicks where a person clicks.</summary>
public partial class PartEntryTests
{
    private const string Brent = "BRENT"; // Brake, Weld, Blast, Finishing; Brake Profile 2 (one step, with image); BlastProfile1; an image
    private const string Plain = "10002"; // no routing, no profile, no image
    private const string Brent3 = "HR11GA-48X120-BRENT3";
    private const string Brent2 = "BRENT2";

    private static readonly int[] AllTabs =
        [PartEntryPage.LaserTab, PartEntryPage.BrakeTab, PartEntryPage.WeldTab, PartEntryPage.BlastTab, PartEntryPage.TapTab, PartEntryPage.FinishingTab];

    [Fact]
    public Task The_navigation_button_opens_the_screen_marks_it_current_and_the_screen_uses_the_shared_parts() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, page) = await OpenAsync(server);
        var button = Nav(window, PageKeys.PartEntry);
        Assert.Contains("current", button.Classes);
        Assert.Single(Nav(window).PageButtons, b => b.Classes.Contains("current"));
        Assert.Equal("Bad Idea - Part Entry", window.Title);
        Assert.Same(page, model.CurrentPage);

        var view = View(window);
        Assert.IsType<PageFrame>(window.Content);
        Assert.Single(view.GetLogicalDescendants().OfType<PageRows>());
        var toolbar = Assert.Single(view.GetLogicalDescendants().OfType<RecordToolbar>());
        Assert.Same(page.Parts, toolbar.DataContext); // the record toolbar for the main list
        Assert.Equal("Part Entry", Assert.Single(view.GetLogicalDescendants().OfType<FilterBlock>()).Title);
        Assert.Contains(view.GetLogicalDescendants().OfType<ImagePanel>(), p => p.Title == "Part Image");

        // Each list on each tab is a ListTable. BRENT has each list: a cut sheet, a brake step and a blast profile.
        Select(page, Brent);
        await UiSession.WaitForAsync(() => page.Part?.ProductId == Brent && page.Steps.Count == 1, "BRENT");
        var lists = new List<string>();
        foreach (var tab in AllTabs)
        {
            UiSession.Click(window, Tab(window, tab));
            Assert.Equal(tab, page.SelectedTab);
            foreach (var list in view.GetVisualDescendants().OfType<ListBox>().Where(l => l.IsEffectivelyVisible))
            {
                Assert.True(ListTable.GetFillWidth(list) && list.Classes.Contains("rows"), $"{AutomationProperties.GetName(list)} is a ListTable");
                lists.Add(AutomationProperties.GetName(list)!);
            }
        }
        Assert.Equal(["Brake steps", "Cut sheets of the part", "Finishing images", "Images of the tap tooling", "Images of the weld profile", "Parts",
                "Parts on the selected cut sheet", "Parts with this blast profile", "Specifications of the weld profile", "Tap tooling of the part",
                "Weld profiles of the part"],
            lists.Distinct().Order(StringComparer.Ordinal));

        // Away and back: the same page and view, with the selected part.
        UiSession.Click(window, Nav(window, PageKeys.LaserQueue));
        Assert.DoesNotContain("current", button.Classes);
        UiSession.Click(window, button);
        Assert.Same(view, View(window));
        Assert.Equal((Brent, Brent), (page.Parts.Selected?.ProductId, page.Part?.ProductId));
        window.Close();
    });

    /// <summary>
    /// The first part of the demo, and the gate on the export data: BRENT with its four processes, its brake profile
    /// with the step image and its blast profile; the seven brake profiles, the two blast profiles and the two part images.
    /// </summary>
    [Fact]
    public Task BRENT_shows_its_four_processes_its_brake_profile_with_the_step_image_and_its_blast_profile() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, page) = await OpenAsync(server);
        Select(page, Brent);
        await UiSession.WaitForAsync(() => page.Part?.ProductId == Brent && page.PartImage.Image is not null, "BRENT with its image");
        UiSession.Settle(window);
        Assert.Equal(["Brake", "Weld", "Blast", "Finishing"],
            View(window).GetVisualDescendants().OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (string)c.Content!));
        Assert.Equal(["Brake", "Weld", "Blast", "Tap", "Finishing"], page.Routing.Select(r => r.Process)); // no Laser box

        UiSession.Click(window, Tab(window, PartEntryPage.BrakeTab));
        await UiSession.WaitForAsync(() => page.Steps.Count == 1 && page.Steps[0].Image.Image is not null, "the step image");
        UiSession.Settle(window);
        Assert.Equal("Brake Profile 2", ((Choice)Combo(window, "Brake profile").SelectedItem!).Id);
        Assert.Equal(["Brake Profile 1", "Brake Profile 2", "Brake Profile 3", "Brake Profile 4", "Brake Profile 5", "Brake Profile 6", "Brake Profile 7"],
            page.BrakeProfiles.Skip(1).Select(p => p.Id));
        var stepImage = Named<Image>(window, "Image of step 1: Description for Profile 2 Step 1");
        Assert.True(stepImage.IsEffectivelyVisible && stepImage.Source is not null && stepImage.Bounds.Width > 20);
        Assert.Equal("Description for Profile 2 Step 1", Field(window, "Description of step 1").Text);
        Assert.Equal("Also used by BRENT2. A change shows on each of them.", page.BrakeUsedByText);

        UiSession.Click(window, Tab(window, PartEntryPage.BlastTab));
        Assert.Equal("BlastProfile1", ((Choice)Combo(window, "Blast profile").SelectedItem!).Id);
        Assert.Equal(["BlastProfile1", "BlastProfile2"], page.BlastProfiles.Skip(1).Select(p => p.Id));
        Assert.Contains(View(window).GetVisualDescendants().OfType<ContentControl>(), c => c.IsEffectivelyVisible && c.Content as string == "FirstTest Blast Profile");

        // The second part image of the export.
        Select(page, "BRENT2");
        await UiSession.WaitForAsync(() => page.Part?.ProductId == "BRENT2" && page.PartImage.Image is not null, "BRENT2 with its image");
        Select(page, Plain);
        await UiSession.WaitForAsync(() => page.Part?.ProductId == Plain, Plain);
        Assert.Null(page.PartImage.Image);
        window.Close();
    });

    /// <summary>
    /// The second part of the demo: a new part on a cut sheet. A second client shows it in its list without a click,
    /// and its own selection stays.
    /// </summary>
    [Fact]
    public Task A_new_part_on_a_cut_sheet_shows_in_a_second_client_without_a_click() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (windowA, _, a) = await OpenAsync(server);
        var (_, _, b) = await OpenAsync(server);
        var selectedInB = b.Parts.Selected!.Id;

        UiSession.Click(windowA, ButtonWithText(windowA, "New Part"));
        Assert.True(a.IsNew);
        Field(windowA, "Product ID").Text = "TEST-PART-1";
        Field(windowA, "Description").Text = "Made by the test";
        Field(windowA, "Cost").Text = 12.50m.ToString("0.00", CultureInfo.CurrentCulture); // as a person of this culture types it
        Field(windowA, "Price").Text = "30";
        UiSession.Click(windowA, Box(windowA, "Brake"));
        UiSession.Click(windowA, Box(windowA, "Finishing"));
        UiSession.Click(windowA, Command(windowA, a.SaveCommand));
        await UiSession.WaitForAsync(() => a.Part?.ProductId == "TEST-PART-1" && !a.IsNew && !a.IsWorking, "the new part is saved");
        Assert.False(a.IsMessageRefusal, a.Message);
        Assert.Equal(("Made by the test", 12.50m, 30m), (a.Part!.Description, a.Part.UnitCost, a.Part.UnitPrice));
        Assert.Equal(["Brake", "Finishing"], a.Part.Processes);
        Assert.DoesNotContain(View(windowA).GetVisualDescendants().OfType<TextBox>(), // the id cannot change any more
            box => AutomationProperties.GetName(box) == "Product ID" && box.IsEffectivelyVisible);

        Field(windowA, "Quantity on the new cut sheet").Text = "6";
        Combo(windowA, "Cut sheet to add the part to").SelectedItem = a.CutSheets.Single(s => s.CutSheetId == Brent3);
        UiSession.Click(windowA, ButtonWithText(windowA, "Add"));
        await UiSession.WaitForAsync(() => a.Sheets.Count == 1, "the part on the cut sheet");
        Assert.False(a.IsMessageRefusal, a.Message);
        UiSession.Click(windowA, Named<ListBox>(windowA, "Cut sheets of the part").ContainerFromIndex(0)!);
        await UiSession.WaitForAsync(() => a.SelectedSheet?.CutSheetId == Brent3 && a.SheetImage.Image is not null, "the parts and the image of the sheet");
        Assert.Contains(a.SelectedSheet!.Parts, p => p.ProductId == "TEST-PART-1" && p.Quantity == 6);

        await UiSession.WaitForAsync(() => b.Parts.Items.Any(r => r.ProductId == "TEST-PART-1" && r.Processes.SequenceEqual(["Brake", "Finishing"])), "the new part in client B");
        Assert.Equal(selectedInB, b.Parts.Selected?.Id);
        Assert.Equal(selectedInB, b.Part?.Id);
        windowA.Close();
    });

    /// <summary>T-06-14: a blast profile made from Part Entry is set on the part. The brake profile stays (T-07-31).</summary>
    [Fact]
    public Task T_06_14_a_blast_profile_made_in_Part_Entry_is_set_on_the_part() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, page) = await OpenAsync(server);
        Select(page, Brent);
        await UiSession.WaitForAsync(() => page.Part?.ProductId == Brent, "BRENT");
        UiSession.Click(window, Tab(window, PartEntryPage.BlastTab));
        UiSession.Click(window, ButtonWithText(window, "New Blast Profile..."));
        var dialog = Assert.IsType<ProfileDialog>(page.Dialog);
        Assert.Equal("New Blast Profile for BRENT", dialog.Title);
        Assert.Equal("Blast Profile ID", dialog.IdLabel); // FileMaker said "Brake Profile ID" here

        Field(window, "Blast Profile ID").Text = "BlastProfile3";
        Field(window, "Profile description").Text = "Glass bead, fine";
        UiSession.Click(window, DialogButton(window, "Save"));
        await UiSession.WaitForAsync(() => dialog.Message is not null, "the refusal");
        Assert.Equal("Type the blast cost, a number.", dialog.Message);
        Assert.Same(dialog, page.Dialog); // the dialog and its text stay
        Assert.Equal("BlastProfile3", Field(window, "Blast Profile ID").Text);

        Field(window, "Blast Cost").Text = 7.25m.ToString(CultureInfo.CurrentCulture); // as a person of this culture types it
        UiSession.Click(window, DialogButton(window, "Save"));
        await UiSession.WaitForAsync(() => page.Dialog is null && page.Part?.Blast?.BlastProfileId == "BlastProfile3", "the new profile on the part");
        Assert.Equal(("Glass bead, fine", 7.25m), (page.Part!.Blast!.Description, page.Part.Blast.BlastCost));
        Assert.Equal("Brake Profile 2", page.Part.Brake!.BrakeProfileId);
        Assert.Equal("Blast profile BlastProfile3 is saved and is the blast profile of part BRENT.", page.Message);
        await UiSession.WaitForAsync(() => ((Choice?)Combo(window, "Blast profile").SelectedItem)?.Id == "BlastProfile3", "the profile in the list");
        var saved = await new ShopClient(server.Address).ProductAsync(page.Part.Id);
        Assert.Equal(("BlastProfile3", "Brake Profile 2"), (saved.Blast!.BlastProfileId, saved.Brake!.BrakeProfileId));
        window.Close();
    });

    /// <summary>Gate: the dialogs keep the focus inside, Esc cancels, and Cancel asks first when there is typed text.</summary>
    [Fact]
    public Task The_dialog_keeps_the_focus_inside_Esc_cancels_and_Cancel_asks_first_when_there_is_typed_text() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, page) = await OpenAsync(server);
        Select(page, Brent);
        await UiSession.WaitForAsync(() => page.Part?.ProductId == Brent, "BRENT");
        UiSession.Click(window, Tab(window, PartEntryPage.BrakeTab));
        var edit = ButtonWithText(window, "Edit Brake Profile...");
        UiSession.Click(window, edit);
        var dialog = Assert.IsType<ProfileDialog>(page.Dialog);
        var box = View(window).FindControl<Border>("DialogBox")!;
        await UiSession.WaitForAsync(() => Focused(window) == Field(window, "Profile description"), "the focus in the dialog");
        Assert.False(View(window).FindControl<Grid>("PageContent")!.IsEffectivelyEnabled); // the page behind waits

        for (var i = 0; i < 12; i++)
        {
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            UiSession.Settle(window);
            Assert.True(Focused(window) is Visual focused && box.IsVisualAncestorOf(focused), $"Tab {i + 1} left the dialog: {Focused(window)}");
        }

        // Esc without typed text: the dialog closes, and the focus goes back to the button that opened it.
        Escape(window);
        Assert.Null(page.Dialog);
        await UiSession.WaitForAsync(() => Focused(window) == edit, "the focus back on Edit Brake Profile");

        // Typed text: Esc and Cancel ask first. Keep Editing keeps the text; Discard drops it and saves nothing.
        UiSession.Click(window, edit);
        dialog = page.Dialog!;
        Field(window, "Profile description").Text = "Typed, not saved";
        Escape(window);
        Assert.Same(dialog, page.Dialog);
        Assert.True(dialog.IsAskingDiscard);
        UiSession.Click(window, DialogButton(window, "Keep Editing"));
        Assert.False(dialog.IsAskingDiscard);
        Assert.Equal("Typed, not saved", Field(window, "Profile description").Text);
        UiSession.Click(window, DialogButton(window, "Cancel"));
        Assert.True(dialog.IsAskingDiscard);
        UiSession.Click(window, DialogButton(window, "Discard"));
        Assert.Null(page.Dialog);
        Assert.Equal("Second Test Brake Profile", (await new ShopClient(server.Address).ProductAsync(page.Part!.Id)).Brake!.Description);
        window.Close();
    });

    /// <summary>
    /// T-07-32 on the screen: a new step image gets the brake profile of the part; another profile for the part moves
    /// no step. A part without a brake profile has no Edit button and no Add Step (allowed_actions).
    /// </summary>
    [Fact]
    public Task T_07_32_a_new_step_image_gets_the_profile_of_the_part_and_another_profile_moves_no_step() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, page) = await OpenAsync(server);
        Select(page, Brent);
        await UiSession.WaitForAsync(() => page.Part?.ProductId == Brent && page.Steps.Count == 1, "BRENT");
        page.ImagePicker = new FakePicker(new PickedImage("bend.png", TestImage()));
        UiSession.Click(window, Tab(window, PartEntryPage.BrakeTab));
        Field(window, "Number of the new step").Text = "2";
        Field(window, "Description of the new step").Text = "Bend the lip";
        UiSession.Click(window, ButtonWithText(window, "Add Step..."));
        await UiSession.WaitForAsync(() => page.Steps.Count == 2 && page.Steps[1].Image.Image is not null, "the new step with its image");
        Assert.Equal("Step 2 is in brake profile Brake Profile 2.", page.Message);

        Combo(window, "Brake profile").SelectedItem = page.BrakeProfiles.Single(p => p.Id == "Brake Profile 1");
        await UiSession.WaitForAsync(() => page.Part?.Brake?.BrakeProfileId == "Brake Profile 1" && !page.IsWorking, "Brake Profile 1 on BRENT");
        Assert.Equal(["Description for Profile 1 Step 1", "Description for Profile 1 Step 2"], page.Steps.Select(s => s.Data.Description));
        var brent2 = await new ShopClient(server.Address).ProductsAsync();
        var other = await new ShopClient(server.Address).ProductAsync(brent2.Single(p => p.ProductId == "BRENT2").Id);
        Assert.Equal(["Description for Profile 2 Step 1", "Bend the lip"], other.Brake!.Steps.Select(s => s.Description)); // the step stayed

        // Remove asks first, and says that each part with the profile loses the step.
        UiSession.Click(window, Named<Button>(window, "Remove step 1"));
        Assert.Equal("Remove step 1 from brake profile Brake Profile 1? Each part with this profile loses the step.", page.StripText);
        UiSession.Click(window, ButtonWithText(window, "Keep"));
        Assert.Equal(2, page.Steps.Count);

        Select(page, Plain);
        await UiSession.WaitForAsync(() => page.Part?.ProductId == Plain, Plain);
        UiSession.Settle(window);
        Assert.DoesNotContain(View(window).GetVisualDescendants().OfType<Button>(), b => b.Content as string == "Edit Brake Profile..." && b.IsEffectivelyVisible);
        Assert.False(ButtonWithText(window, "Add Step...").IsEffectivelyEnabled);
        Assert.True(ButtonWithText(window, "New Brake Profile...").IsEffectivelyEnabled);
        window.Close();
    });

    /// <summary>T-05-05 and T-06-17 on the screen: the same part saved in two clients; the second gets the conflict message and keeps its text.</summary>
    [Fact]
    public Task The_same_part_saved_in_two_clients_gives_a_conflict_message_in_the_second_and_the_text_stays() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (windowA, _, a) = await OpenAsync(server);
        var (windowB, _, b) = await OpenAsync(server);
        Select(a, Brent);
        Select(b, Brent);
        await UiSession.WaitForAsync(() => a.Part?.ProductId == Brent && b.Part?.ProductId == Brent, "both show BRENT");

        Field(windowB, "Description").Text = "Typed in B";
        Field(windowA, "Description").Text = "Saved by A";
        UiSession.Click(windowA, Box(windowA, "Tap"));
        UiSession.Click(windowA, Command(windowA, a.SaveCommand));
        await UiSession.WaitForAsync(() => a.Part?.Description == "Saved by A", "A saved");

        // B gets the change in its list; its selection stays, and its form keeps the typed text (the routing is part of the form).
        await UiSession.WaitForAsync(() => b.Parts.Items.Single(r => r.ProductId == Brent).Description == "Saved by A", "the list of B");
        Assert.False(Box(windowB, "Tap").IsChecked);
        Assert.Equal(Brent, b.Parts.Selected?.ProductId);
        Assert.Equal("Typed in B", Field(windowB, "Description").Text);

        UiSession.Click(windowB, Command(windowB, b.SaveCommand));
        await UiSession.WaitForAsync(() => b.Message is not null, "the answer to B");
        Assert.True(b.IsConflict);
        Assert.Equal("A different client changed part BRENT. Your text stays: Save again to keep it, or Reload.", b.Message);
        Assert.Equal("Typed in B", Field(windowB, "Description").Text);
        Assert.Equal("Saved by A", (await new ShopClient(server.Address).ProductAsync(b.Part!.Id)).Description);
        UiSession.Click(windowB, ButtonWithText(windowB, "Reload"));
        await UiSession.WaitForAsync(() => Field(windowB, "Description").Text == "Saved by A", "Reload shows the change of A");
        Assert.True(Box(windowB, "Tap").IsChecked);
        Assert.False(b.IsDirty);

        // While the form has typed text, the image and the profiles wait: they would change the version of the form.
        Field(windowB, "Cost").Text = "abc";
        UiSession.Settle(windowB);
        Assert.False(ButtonWithText(windowB, "Change Image...").IsEffectivelyEnabled);
        UiSession.Click(windowB, Command(windowB, b.SaveCommand));
        Assert.Equal("The cost must be a number, for example 12.50.", b.Message);
        windowA.Close();
        windowB.Close();
    });

    [Theory]
    [InlineData(1024, 700)]
    [InlineData(1400, 860)]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)]
    public Task Nothing_is_cut_off_and_the_page_fills_the_window_on_each_tab(int width, int height) => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, page) = await OpenAsync(server, width, height);
        Select(page, Brent);
        await UiSession.WaitForAsync(() => page.Part?.ProductId == Brent && page.PartImage.Image is not null && page.Steps.All(s => s.Image.Image is not null), "BRENT");
        page.SelectedSheetRow = page.Sheets.Single(s => s.Data.CutSheetId == Brent3);
        await UiSession.WaitForAsync(() => page.SelectedSheet is not null && page.SheetImage.Image is not null, "the selected sheet");
        page.Message = "A different client changed part BRENT. Your text stays: Save again to keep it, or Reload.";
        page.IsMessageRefusal = true;
        page.IsConflict = true;
        Assert.Equal(new Size(width, height), window.ClientSize);

        foreach (var tab in AllTabs)
        {
            if (tab == PartEntryPage.WeldTab)
            {
                // BRENT2 has each row of the Weld, Tap and Finishing tabs: four weld profiles, two tap tooling, notes and an image.
                Select(page, Brent2);
                await UiSession.WaitForAsync(() => page.Part?.ProductId == Brent2 && TabImagesShown(page), "BRENT2 with its images");
                page.Message = "A different client changed a specification of weld profile BrentWeldProfile1. Your text stays: Save again to keep it, or Undo.";
                page.IsMessageRefusal = true;
            }
            page.SelectedTab = tab;
            UiSession.Settle(window);
            var view = View(window);
            Assert.Empty(Layout.CutOff(window, view).Select(p => $"tab {tab}: {p}"));
            foreach (var scroll in view.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible && s.TemplatedParent is null))
                Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5 && scroll.Extent.Width <= scroll.Viewport.Width + 0.5,
                    $"Tab {tab}: the panels scroll: extent {scroll.Extent}, viewport {scroll.Viewport}.");
            var panels = view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("panel") && b.IsEffectivelyVisible).Select(b => Layout.Box(window, b)).ToList();
            Assert.InRange(width - panels.Max(p => p.Right), 0, Layout.MaxGap);
            Assert.InRange(height - panels.Max(p => p.Bottom), 0, Layout.MaxGap);
            Assert.InRange(panels.Min(p => p.Left), 0, Layout.MaxGap);
        }

        page.SelectedTab = PartEntryPage.WeldTab;
        UiSession.Settle(window);
        var welds = Named<ListBox>(window, "Weld profiles of the part");
        Assert.True(welds.Bounds.Height >= welds.GetRealizedContainers().First().Bounds.Height * 3, "Three weld profiles show.");
        var weldImage = Named<ListBox>(window, "Images of the weld profile").GetVisualDescendants().OfType<Image>().First();
        Assert.True(weldImage.Bounds.Width >= 100 && weldImage.Bounds.Height >= 60, $"A weld image is {weldImage.Bounds.Size}.");

        var imageOfBrent2 = page.PartImage.Image;
        Select(page, Brent);
        await UiSession.WaitForAsync(() => page.Part?.ProductId == Brent && page.PartImage.Image is { } shown && shown != imageOfBrent2
            && page.Steps.All(s => s.Image.Image is not null), "BRENT again");
        page.SelectedTab = PartEntryPage.BrakeTab;
        UiSession.Settle(window);
        var steps = Named<ListBox>(window, "Brake steps");
        Assert.True(steps.Bounds.Height >= steps.GetRealizedContainers().First().Bounds.Height * 2, "Two steps show.");
        var parts = Named<ListBox>(window, "Parts");
        Assert.True(parts.Bounds.Height >= parts.GetRealizedContainers().First().Bounds.Height * 4, "At least four parts show.");
        var image = View(window).GetVisualDescendants().OfType<ImagePanel>().Single(p => p.Title == "Part Image").GetVisualDescendants().OfType<Image>().Single();
        var frame = (Control)image.GetVisualParent()!;
        Assert.True(image.Bounds.Width >= frame.Bounds.Width - 20 || image.Bounds.Height >= frame.Bounds.Height - 20,
            $"The part image is {image.Bounds.Size} in a frame of {frame.Bounds.Size}.");

        // The dialog fits too.
        UiSession.Click(window, ButtonWithText(window, "Edit Brake Profile..."));
        UiSession.Settle(window);
        Assert.Empty(Layout.CutOff(window, View(window).FindControl<Border>("DialogBox")!));
        window.Close();
    });

    // -----------------------------------------------------------------------------------------------------------------

    /// <summary>A connected main window, with Part Entry opened by a click on its navigation button.</summary>
    private static async Task<(MainWindow Window, MainViewModel Model, PartEntryPage Page)> OpenAsync(TestServer server, int width = 1400, int height = 860)
    {
        var (window, model, _) = await UiSession.OpenAsync(server, width, height);
        UiSession.Click(window, Nav(window, PageKeys.PartEntry));
        var page = Assert.IsType<PartEntryPage>(model.CurrentPage);
        await UiSession.WaitForAsync(() => page.Parts.Items.Count > 0 && page.Part is not null && page.Routing.Count > 0 && page.BrakeProfiles.Count > 0,
            "Part Entry with its first part");
        UiSession.Settle(window);
        return (window, model, page);
    }

    private static void Select(PartEntryPage page, string productId) => page.Parts.Selected = page.Parts.Items.Single(r => r.ProductId == productId);

    private static void Escape(Window window)
    {
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        UiSession.Settle(window);
    }

    private static IInputElement? Focused(Window window) => window.FocusManager?.GetFocusedElement();

    private static NavigationBar Nav(Window window) => window.GetLogicalDescendants().OfType<NavigationBar>().Single();

    private static Button Nav(Window window, string key) => Nav(window).PageButtons.Single(b => (string)b.CommandParameter! == key);

    private static PartEntryView View(Window window) => window.GetVisualDescendants().OfType<PartEntryView>().Single();

    private static TabItem Tab(Window window, int index) => View(window).GetVisualDescendants().OfType<TabControl>().Single().GetVisualDescendants().OfType<TabItem>().ElementAt(index);

    private static T Named<T>(Window window, string name) where T : Control =>
        View(window).GetVisualDescendants().OfType<T>().Single(c => AutomationProperties.GetName(c) == name && c.IsEffectivelyVisible);

    private static TextBox Field(Window window, string name) => Named<TextBox>(window, name);

    private static ComboBox Combo(Window window, string name) => Named<ComboBox>(window, name);

    private static CheckBox Box(Window window, string process) => Named<CheckBox>(window, process);

    private static Button ButtonWithText(Window window, string text) =>
        View(window).GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == text && b.IsEffectivelyVisible && b.FindAncestorOfType<ListBoxItem>() is null);

    private static Button DialogButton(Window window, string text) =>
        View(window).FindControl<Border>("DialogBox")!.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == text && b.IsEffectivelyVisible);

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
                if (control.FindAncestorOfType<ScrollBar>() is not null) continue;
                if (control.TemplatedParent is TextBox or ComboBox) continue; // the parts of a box: the box itself is checked
                // A row of a list can scroll out of view; the text in it must still fit (the next check).
                var inRow = control.FindAncestorOfType<ListBoxItem>() is not null;
                var box = Box(window, control);
                var visible = box.Intersect(shown);
                foreach (var parent in control.GetVisualAncestors().OfType<Visual>())
                    if (parent.ClipToBounds && parent != window) visible = visible.Intersect(Box(window, parent));
                if (!inRow && (visible.Width < box.Width - 0.5 || visible.Height < box.Height - 0.5))
                    problems.Add($"{Describe(control)} at {box} shows only {visible}");
                // An empty box shows its whole placeholder: the text that says what to type.
                if (control is TextBox { Text: null or "", PlaceholderText.Length: > 0 } empty
                    && empty.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault() is { } inside && inside.Extent.Width > inside.Viewport.Width + 0.5)
                    problems.Add($"{Describe(control)} shows its placeholder \"{empty.PlaceholderText}\" in {inside.Viewport.Width:0.0} of {inside.Extent.Width:0.0}");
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
