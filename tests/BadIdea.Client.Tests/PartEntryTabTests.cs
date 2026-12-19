using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using BadIdea.Client.Pages;
using BadIdea.Client.Records;
using BadIdea.Client.Shared;
using BadIdea.Contracts;

namespace BadIdea.Client.Tests;

/// <summary>The Weld, Tap and Finishing tabs of UI-03 Part Entry (OP-PROD-04), in the real window against a real server.</summary>
public partial class PartEntryTests
{
    /// <summary>
    /// The demo of #5: BRENT2 shows its four weld profiles in sequence order with their specifications, two tap tooling
    /// rows, and the finishing notes with an image. A selected weld profile or tooling shows its own rows and images.
    /// </summary>
    [Fact]
    public Task BRENT2_shows_its_weld_profiles_tap_tooling_and_finishing_and_a_selected_profile_shows_its_own_rows() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, page) = await OpenBrent2Async(server);

        UiSession.Click(window, Tab(window, PartEntryPage.WeldTab));
        Assert.Equal(["1 BrentWeldProfile1 First Test Weld Profile", "2 BrentWeldProfile2 Second Test Weld Profile",
                "3 BrentWeldProfile3 Third Test Weld Profile", "4 BrentWeldProfile4 Fourth Test Weld Profile"],
            page.Welds.Select(w => $"{w.SequenceText} {w.Data.WeldProfileId} {w.Data.Description}"));
        Assert.Equal(["1", "2", "3", "4"], RowTexts(window, "Weld profiles of the part", "Sequence of "));
        Assert.Equal("BrentWeldProfile1", page.SelectedWeld?.Data.WeldProfileId);
        Assert.Equal(["Welder1 1509 Wire1 Gas1", "Welder2 100 Wire3 Gas3", "Welder1 150 Wire4 Gas4", "Welder2 90 Wire9 Gas9"],
            page.SelectedWeld!.Specs.Select(s => $"{s.WelderText} {s.AmperageText} {s.WireText} {s.GasText}"));
        Assert.Equal(4, Named<ListBox>(window, "Specifications of the weld profile").ItemCount);
        Assert.Equal(2, Named<ListBox>(window, "Images of the weld profile").ItemCount);
        Assert.Equal("Also used by BRENT. A change shows on each of them.", page.WeldUsedByText);

        UiSession.Click(window, Named<ListBox>(window, "Weld profiles of the part").ContainerFromIndex(1)!);
        await UiSession.WaitForAsync(() => page.SelectedWeld?.Images.All(i => i.Image.Image is not null) == true, "the images of BrentWeldProfile2");
        Assert.Equal("BrentWeldProfile2", page.SelectedWeld!.Data.WeldProfileId);
        Assert.Equal(["Welder2 135", "Welder2 900"], page.SelectedWeld.Specs.Select(s => $"{s.WelderText} {s.AmperageText}"));
        var weld2 = await FileNamesAsync(server, page.SelectedWeld.Images.Select(i => i.Data.FileId));
        Assert.Equal(["61UX96_AS01.jpeg"], weld2);
        Assert.Equal(2, Named<ListBox>(window, "Specifications of the weld profile").ItemCount);
        Assert.Equal(1, Named<ListBox>(window, "Images of the weld profile").ItemCount);

        UiSession.Click(window, Tab(window, PartEntryPage.TapTab));
        Assert.Equal(["1 TapProfile2 Description for Tap Profile 2 Notes for Tap Profile 2", "3 TapProfile3  "],
            page.Taps.Select(t => $"{t.SequenceText} {t.Data.TapToolingId} {t.Data.Description} {t.Data.Notes}"));
        Assert.Equal(["download (5).jpeg", "download (3).jpeg"], await FileNamesAsync(server, page.SelectedTap!.Images.Select(i => i.Data.FileId)));
        UiSession.Click(window, Named<ListBox>(window, "Tap tooling of the part").ContainerFromIndex(1)!);
        await UiSession.WaitForAsync(() => page.SelectedTap?.Data.TapToolingId == "TapProfile3" && page.SelectedTap.Images.All(i => i.Image.Image is not null), "TapProfile3");
        Assert.Equal(["Tapping-Tool-Rendering.jpg"], await FileNamesAsync(server, page.SelectedTap!.Images.Select(i => i.Data.FileId)));
        Assert.Equal(1, Named<ListBox>(window, "Images of the tap tooling").ItemCount);

        UiSession.Click(window, Tab(window, PartEntryPage.FinishingTab));
        Assert.Equal("Finishing notes for part BRENT2", Field(window, "Finishing notes").Text);
        Assert.Equal(["download (1).jpeg"], await FileNamesAsync(server, page.FinishingImages.Select(i => i.Data.FileId)));
        Assert.NotNull(Named<ListBox>(window, "Finishing images").GetVisualDescendants().OfType<Image>().Single().Source);
        window.Close();
    });

    /// <summary>
    /// T-07-32 for weld and tap parts on the screen: a new specification and image go to the weld profile of the selected
    /// link, and no row of another profile moves. A new tap link takes its place in the sequence order. Removing a tap link
    /// asks first, says the tooling stays, and the tooling keeps its images (BR-PROD-05, D-12).
    /// </summary>
    [Fact]
    public Task T_07_32_new_rows_get_the_selected_profile_and_a_removed_tap_link_keeps_the_tooling() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, page) = await OpenBrent2Async(server);
        var client = new ShopClient(server.Address);
        var brentBefore = await client.ProductAsync(await IdOfAsync(server, Brent));

        UiSession.Click(window, Tab(window, PartEntryPage.WeldTab));
        UiSession.Click(window, Named<ListBox>(window, "Weld profiles of the part").ContainerFromIndex(2)!);
        await UiSession.WaitForAsync(() => page.SelectedWeld?.Data.WeldProfileId == "BrentWeldProfile3", "BrentWeldProfile3");
        Combo(window, "Welder of the new specification").SelectedItem = "Welder2";
        Field(window, "Amperage of the new specification").Text = "145";
        Field(window, "Wire of the new specification").Text = "ER70S-6";
        Field(window, "Gas of the new specification").Text = "C25";
        UiSession.Click(window, Named<Button>(window, "Add the specification"));
        await UiSession.WaitForAsync(() => page.SelectedWeld!.Specs.Count == 3 && !page.IsWorking, "the new specification");
        Assert.Equal("The specification is in weld profile BrentWeldProfile3.", page.Message);
        Assert.Equal("", Field(window, "Amperage of the new specification").Text); // the add row is empty again

        page.ImagePicker = new FakePicker(new PickedImage("weld.png", TestImage()));
        UiSession.Click(window, Named<Button>(window, "Add an image to the weld profile"));
        await UiSession.WaitForAsync(() => page.SelectedWeld!.Images.Count == 3 && page.SelectedWeld.Images.All(i => i.Image.Image is not null), "the new weld image");

        var saved = await client.ProductAsync(page.Part!.Id);
        var weld3 = saved.Welds.Single(w => w.WeldProfileId == "BrentWeldProfile3");
        Assert.Contains(weld3.Specs, s => s is { WelderId: "Welder2", Amperage: 145m, Wire: "ER70S-6", Gas: "C25" });
        Assert.Equal("weld.png", (await FileNamesAsync(server, weld3.Images.Select(i => i.FileId))).Last());
        Assert.Equal([4, 2, 3, 1], saved.Welds.Select(w => w.Specs.Count)); // only BrentWeldProfile3 has a new spec
        Assert.Equal([2, 1, 3, 1], saved.Welds.Select(w => w.Images.Count));
        var brentAfter = await client.ProductAsync(brentBefore.Id);
        Assert.Equal(brentBefore.Welds.Select(w => (w.Specs.Count, w.Images.Count)), brentAfter.Welds.Select(w => (w.Specs.Count, w.Images.Count)));

        // A new tap link takes its place in the sequence order.
        UiSession.Click(window, Tab(window, PartEntryPage.TapTab));
        Field(window, "Sequence of the new tap tooling").Text = "2";
        Combo(window, "Tap tooling to add").SelectedItem = page.TapToolingChoices.Single(t => t.Id == "TapProfile1");
        UiSession.Click(window, Named<Button>(window, "Add the tap tooling"));
        await UiSession.WaitForAsync(() => page.Taps.Count == 3 && !page.IsWorking, "the new tap link");
        Assert.Equal(["1 TapProfile2", "2 TapProfile1", "3 TapProfile3"], page.Taps.Select(t => $"{t.SequenceText} {t.Data.TapToolingId}"));
        Assert.Equal(["1", "2", "3"], RowTexts(window, "Tap tooling of the part", "Sequence of "));
        Assert.Equal("TapProfile1", page.SelectedTap?.Data.TapToolingId); // the new link is selected
        await UiSession.WaitForAsync(() => page.SelectedTap!.Images.Count == 1 && page.SelectedTap.Images[0].Image.Image is not null, "its image");

        // Remove asks first and says the tooling stays; Keep keeps the link.
        UiSession.Click(window, Named<Button>(window, "Remove TapProfile2"));
        Assert.Equal("Remove tap tooling TapProfile2 from part BRENT2? The tooling and its images stay for the other parts.", page.StripText);
        UiSession.Click(window, ButtonWithText(window, "Keep"));
        Assert.Equal(3, page.Taps.Count);
        UiSession.Click(window, Named<Button>(window, "Remove TapProfile2"));
        UiSession.Click(window, ButtonWithText(window, "Remove"));
        await UiSession.WaitForAsync(() => page.Taps.Count == 2 && !page.IsWorking, "the link is removed");
        Assert.Equal("Tap tooling TapProfile2 is no longer on part BRENT2. The tooling stays.", page.Message);

        var choices = await client.ProductChoicesAsync();
        Assert.Contains(choices.TapTooling, t => t.Id == "TapProfile2");
        var relinked = await client.LinkTapToolingAsync(page.Part!.Id, new NewTapLink("TapProfile2", 9));
        Assert.Equal(["download (5).jpeg", "download (3).jpeg"],
            await FileNamesAsync(server, relinked.Taps.Single(t => t.TapToolingId == "TapProfile2").Images.Select(i => i.FileId)));
        window.Close();
    });

    /// <summary>
    /// Live updates: a change by another client shows on the tabs, and the selected weld profile and tooling stay
    /// selected, even when a new sequence moves the selected row.
    /// </summary>
    [Fact]
    public Task A_change_in_another_client_shows_on_the_tabs_and_the_selection_stays() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, page) = await OpenBrent2Async(server);
        UiSession.Click(window, Tab(window, PartEntryPage.WeldTab));
        var list = Named<ListBox>(window, "Weld profiles of the part");
        UiSession.Click(window, list.ContainerFromIndex(2)!);
        await UiSession.WaitForAsync(() => page.SelectedWeld?.Data.WeldProfileId == "BrentWeldProfile3", "BrentWeldProfile3");
        var selectedRow = page.SelectedWeld;
        var other = new ShopClient(server.Address);
        var part = await other.ProductAsync(page.Part!.Id);
        var weld3 = part.Welds.Single(w => w.WeldProfileId == "BrentWeldProfile3");

        await other.AddWeldSpecAsync(part.Id, weld3.Id, new NewWeldSpec("Welder1", 160m, "Wire7", "Gas7"));
        await UiSession.WaitForAsync(() => page.SelectedWeld?.Specs.Count == 3, "the new spec from the other client");
        Assert.Same(selectedRow, page.SelectedWeld);
        Assert.Equal(3, Named<ListBox>(window, "Specifications of the weld profile").ItemCount);

        part = await other.ProductAsync(part.Id);
        weld3 = part.Welds.Single(w => w.WeldProfileId == "BrentWeldProfile3");
        await other.EditWeldLinkAsync(part.Id, weld3.Id, new LinkEdit(weld3.Version, 9));
        await UiSession.WaitForAsync(() => page.Welds.Last().Data.WeldProfileId == "BrentWeldProfile3", "BrentWeldProfile3 moves to the end");
        Assert.Equal(["1", "2", "4", "9"], page.Welds.Select(w => w.SequenceText));
        Assert.Same(selectedRow, page.SelectedWeld);
        UiSession.Settle(window);
        Assert.Equal(3, list.SelectedIndex);

        await other.EditProductAsync(part.Id, NotesEdit(await other.ProductAsync(part.Id), "Changed in the other client"));
        await UiSession.WaitForAsync(() => page.EditFinishingNotes == "Changed in the other client", "the new notes");
        Assert.Same(selectedRow, page.SelectedWeld);
        window.Close();
    });

    /// <summary>
    /// The version of each row is sent: when another client saved the row first, the 409 shows the current row and the
    /// typed text stays, for a specification, a sequence and the finishing notes.
    /// </summary>
    [Fact]
    public Task A_stale_row_keeps_the_typed_text_and_shows_the_current_data() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, page) = await OpenBrent2Async(server);
        var other = new ShopClient(server.Address);
        var part = await other.ProductAsync(page.Part!.Id);
        UiSession.Click(window, Tab(window, PartEntryPage.WeldTab));

        // A specification.
        var spec = part.Welds[0].Specs[0];
        var amperage = Named<ListBox>(window, "Specifications of the weld profile").ContainerFromIndex(0)!
            .GetVisualDescendants().OfType<TextBox>().Single(t => AutomationProperties.GetName(t) == "Amperage");
        var row = page.SelectedWeld!.Specs[0];
        amperage.Text = "130"; // typed before the change of the other client
        await other.EditWeldSpecAsync(part.Id, part.Welds[0].Id, spec.Id, new WeldSpecEdit(spec.Version, "Welder1", 125m, "Wire1", "Gas1"));
        await UiSession.WaitForAsync(() => page.Part!.Welds[0].Specs[0].Amperage == 125m, "the event of the other client");
        Assert.True(row.IsChanged);
        UiSession.Settle(window);
        UiSession.Click(window, Command(window, row.SaveCommand));
        await UiSession.WaitForAsync(() => !page.IsWorking && page.IsMessageRefusal, "the refusal");
        Assert.Equal("A different client changed a specification of weld profile BrentWeldProfile1. Your text stays: Save again to keep it, or Undo.", page.Message);
        Assert.Equal("130", amperage.Text);
        Assert.Equal(125m, row.Data.Amperage); // the current data of the 409
        UiSession.Click(window, Command(window, row.SaveCommand));
        await UiSession.WaitForAsync(() => row.Data.Amperage == 130m && !row.IsChanged, "saved again");

        // A sequence: typed, then the other client saves the row first.
        var weld2 = page.Welds.Single(w => w.Data.WeldProfileId == "BrentWeldProfile2");
        Field(window, "Sequence of BrentWeldProfile2").Text = "5";
        part = await other.ProductAsync(part.Id);
        var link2 = part.Welds.Single(w => w.WeldProfileId == "BrentWeldProfile2");
        await other.EditWeldLinkAsync(part.Id, link2.Id, new LinkEdit(link2.Version, 8));
        await UiSession.WaitForAsync(() => weld2.Data.Sequence == 8, "the event of the other client");
        Assert.Equal("5", Field(window, "Sequence of BrentWeldProfile2").Text);
        UiSession.Settle(window);
        UiSession.Click(window, Command(window, weld2.SaveCommand));
        await UiSession.WaitForAsync(() => !page.IsWorking && page.IsMessageRefusal, "the refusal of the sequence");
        Assert.Equal("A different client changed weld profile BrentWeldProfile2 of part BRENT2. Your text stays: Save again to keep it, or Undo.", page.Message);
        Assert.Equal("5", Field(window, "Sequence of BrentWeldProfile2").Text);
        Assert.Equal(8, (await other.ProductAsync(part.Id)).Welds.Single(w => w.WeldProfileId == "BrentWeldProfile2").Sequence);
        UiSession.Click(window, Command(window, weld2.SaveCommand));
        await UiSession.WaitForAsync(() => weld2.Data.Sequence == 5 && !weld2.IsChanged, "saved again");

        // The finishing notes.
        UiSession.Click(window, Tab(window, PartEntryPage.FinishingTab));
        Field(window, "Finishing notes").Text = "Typed here";
        part = await other.ProductAsync(part.Id);
        await other.EditProductAsync(part.Id, NotesEdit(part, "Saved by the other client"));
        await UiSession.WaitForAsync(() => page.Part!.FinishingNotes == "Saved by the other client", "the event of the other client");
        Assert.Equal("Typed here", Field(window, "Finishing notes").Text);
        UiSession.Click(window, Named<Button>(window, "Save the part"));
        await UiSession.WaitForAsync(() => !page.IsWorking && page.IsConflict, "the conflict of the notes");
        Assert.Equal("Typed here", Field(window, "Finishing notes").Text);
        Assert.Equal("Saved by the other client", page.Part!.FinishingNotes);
        UiSession.Click(window, Named<Button>(window, "Save the part"));
        await UiSession.WaitForAsync(() => !page.IsWorking && !page.IsConflict && page.Part!.FinishingNotes == "Typed here", "the notes saved again");
        Assert.Equal("Typed here", (await other.ProductAsync(part.Id)).FinishingNotes);
        window.Close();
    });

    /// <summary>The buttons follow allowed_actions: a row without edit or remove has no Remove button and no editable box.</summary>
    [Fact]
    public Task The_tab_buttons_follow_the_allowed_actions() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, page) = await OpenBrent2Async(server);
        UiSession.Click(window, Tab(window, PartEntryPage.WeldTab));
        Assert.True(Named<Button>(window, "Remove BrentWeldProfile2").IsEffectivelyVisible);
        Assert.True(Named<Button>(window, "Add the weld profile").IsEffectivelyEnabled);
        Assert.True(Named<Button>(window, "Add an image to the weld profile").IsEffectivelyEnabled);
        Assert.Equal(2, Named<ListBox>(window, "Images of the weld profile").GetVisualDescendants().OfType<Button>().Count(b => b.IsEffectivelyVisible));

        var weld2 = page.Welds[1];
        weld2.Update(weld2.Data with { AllowedActions = [] });
        var weld1 = page.Welds[0];
        weld1.Update(weld1.Data with { AllowedActions = [ProductActions.Edit], Images = [.. weld1.Data.Images.Select(i => i with { AllowedActions = [] })] });
        page.SelectedWeld = weld2;
        page.SelectedWeld = weld1;
        UiSession.Settle(window);
        Assert.DoesNotContain(View(window).GetVisualDescendants().OfType<Button>(),
            b => AutomationProperties.GetName(b) is "Remove BrentWeldProfile1" or "Remove BrentWeldProfile2" && b.IsEffectivelyVisible);
        Assert.False(Field(window, "Sequence of BrentWeldProfile2").IsEffectivelyEnabled);
        Assert.True(Field(window, "Sequence of BrentWeldProfile1").IsEffectivelyEnabled);
        Assert.False(Named<Button>(window, "Add the specification").IsEffectivelyEnabled);
        Assert.False(Named<Button>(window, "Add an image to the weld profile").IsEffectivelyEnabled);
        Assert.DoesNotContain(Named<ListBox>(window, "Images of the weld profile").GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible);

        // A new part that is not saved yet has no tab commands.
        UiSession.Click(window, ButtonWithText(window, "New Part"));
        UiSession.Settle(window);
        Assert.False(page.CanLinkWeld || page.CanLinkTap || page.CanAddFinishingImage);
        window.Close();
    });

    // -----------------------------------------------------------------------------------------------------------------

    private static bool TabImagesShown(PartEntryPage page) =>
        page.Welds.Count > 0 && page.Welds.All(w => w.Images.All(i => i.Image.Image is not null))
        && page.Taps.All(t => t.Images.All(i => i.Image.Image is not null)) && page.FinishingImages.All(i => i.Image.Image is not null);

    private static async Task<(MainWindow Window, MainViewModel Model, PartEntryPage Page)> OpenBrent2Async(TestServer server)
    {
        var (window, model, page) = await OpenAsync(server);
        Select(page, Brent2);
        await UiSession.WaitForAsync(() => page.Part?.ProductId == Brent2 && TabImagesShown(page), "BRENT2 with its images");
        return (window, model, page);
    }

    /// <summary>An edit of the part by another client that changes only the finishing notes.</summary>
    private static ProductEdit NotesEdit(ProductDetail part, string notes) =>
        new(part.Version, part.Description, part.UnitCost, part.UnitPrice, part.Processes, notes);

    private static async Task<long> IdOfAsync(TestServer server, string productId) =>
        (await new ShopClient(server.Address).ProductsAsync()).Single(p => p.ProductId == productId).Id;

    private static async Task<List<string>> FileNamesAsync(TestServer server, IEnumerable<long?> fileIds)
    {
        var ids = fileIds.Select(id => id!.Value).ToList();
        using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={server.DatabasePath};Mode=ReadOnly");
        await db.OpenAsync();
        var names = new Dictionary<long, string>();
        foreach (var id in ids)
        {
            using var command = db.CreateCommand();
            command.CommandText = "SELECT filename FROM stored_file WHERE id = $id";
            command.Parameters.AddWithValue("$id", id);
            names[id] = (string)(await command.ExecuteScalarAsync())!;
        }
        return [.. ids.Select(id => names[id])];
    }

    /// <summary>The text of each box in the rows of a list whose name starts with a prefix, in the order on the screen.</summary>
    private static List<string> RowTexts(Window window, string list, string prefix) =>
        [.. Named<ListBox>(window, list).GetVisualDescendants().OfType<TextBox>()
            .Where(t => AutomationProperties.GetName(t)?.StartsWith(prefix, StringComparison.Ordinal) == true && t.IsEffectivelyVisible)
            .OrderBy(t => t.TranslatePoint(default, window)!.Value.Y).Select(t => t.Text ?? "")];
}
