using System.Collections.ObjectModel;
using System.Globalization;
using BadIdea.Client.Shared;
using BadIdea.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client.Pages;

/// <summary>
/// The Weld, Tap and Finishing tabs of Part Entry (OP-PROD-04). The tabs link existing weld profiles and tap tooling to
/// the part, in the order of their sequence; UI-12 makes new ones (#19). The selected weld profile shows its own specs and
/// images, the selected tooling its own images (the client state that replaces gFilterWeldProfileID and
/// gFilterTapToolingID). Each row saves with its own version, so the tabs do not wait for the form of the part.
/// </summary>
public partial class PartEntryPage
{
    // The values of the pickers
    public ObservableCollection<Choice> WeldProfiles { get; } = [];
    public ObservableCollection<Choice> TapToolingChoices { get; } = [];
    public ObservableCollection<string> Welders { get; } = [];

    // Weld tab
    public ObservableCollection<WeldLinkRow> Welds { get; } = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanAddSpec), nameof(CanAddWeldImage), nameof(WeldUsedByText), nameof(HasSelectedWeld))]
    public partial WeldLinkRow? SelectedWeld { get; set; }

    [ObservableProperty] public partial Choice? NewWeldProfile { get; set; }
    [ObservableProperty] public partial string NewWeldSequence { get; set; } = "";
    [ObservableProperty] public partial string? NewSpecWelder { get; set; }
    [ObservableProperty] public partial string NewSpecAmperage { get; set; } = "";
    [ObservableProperty] public partial string NewSpecWire { get; set; } = "";
    [ObservableProperty] public partial string NewSpecGas { get; set; } = "";

    // Tap tab
    public ObservableCollection<TapLinkRow> Taps { get; } = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanAddTapImage), nameof(TapUsedByText), nameof(HasSelectedTap))]
    public partial TapLinkRow? SelectedTap { get; set; }

    [ObservableProperty] public partial Choice? NewTapTooling { get; set; }
    [ObservableProperty] public partial string NewTapSequence { get; set; } = "";

    // Finishing tab: the notes are a field of the part form; the images are rows of their own.
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDirty))] public partial string EditFinishingNotes { get; set; } = "";
    public ObservableCollection<ImageRow> FinishingImages { get; } = [];

    public bool HasSelectedWeld => SelectedWeld is not null;
    public bool HasSelectedTap => SelectedTap is not null;
    public bool ShowNoWelds => HasPart && Welds.Count == 0;
    public bool ShowNoTaps => HasPart && Taps.Count == 0;
    public bool CanLinkWeld => Allows(ProductActions.LinkWeldProfile);
    public bool CanLinkTap => Allows(ProductActions.LinkTapTooling);
    public bool CanAddFinishingImage => Allows(ProductActions.AddFinishingImage);
    public bool CanAddSpec => SelectedWeld?.Data.AllowedActions.Contains(ProductActions.AddSpec) == true;
    public bool CanAddWeldImage => SelectedWeld?.Data.AllowedActions.Contains(ProductActions.AddImage) == true;
    public bool CanAddTapImage => SelectedTap?.Data.AllowedActions.Contains(ProductActions.AddImage) == true;
    public string? WeldUsedByText => UsedByText(SelectedWeld?.Data.UsedBy);
    public string? TapUsedByText => UsedByText(SelectedTap?.Data.UsedBy);

    /// <summary>A removal on the Weld, Tap or Finishing tab that waits for Remove or Keep in the strip.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsAsking), nameof(StripText), nameof(IsStripWarning), nameof(RemovalQuestion))]
    public partial PendingRemoval? TabRemoval { get; private set; }

    partial void OnEditFinishingNotesChanged(string value) => NotifyForm();

    private void LoadTabChoices(ProductChoices choices)
    {
        Replace(WeldProfiles, choices.WeldProfiles);
        Replace(TapToolingChoices, choices.TapTooling);
        Replace(Welders, choices.Welders);
    }

    /// <summary>The rows keep their objects and the selection stays. A part shown for the first time selects its first rows.</summary>
    private async Task ShowTabsAsync(ShopClient client, ProductDetail part, bool samePart)
    {
        Merge(Welds, part.Welds, w => w.Id, w => new WeldLinkRow(this, w), (row, w) => row.Update(w));
        Merge(Taps, part.Taps, t => t.Id, t => new TapLinkRow(this, t), (row, t) => row.Update(t));
        Merge(FinishingImages, part.FinishingImages, i => i.Id, i => new ImageRow(i, () => AskRemoveFinishing(FinishingImages.First(r => r.Id == i.Id))), (row, i) => row.Update(i));
        if (!samePart || SelectedWeld is { } weld && !Welds.Contains(weld)) SelectedWeld = Welds.FirstOrDefault();
        if (!samePart || SelectedTap is { } tap && !Taps.Contains(tap)) SelectedTap = Taps.FirstOrDefault();
        if (TabRemoval is { } removal && !removal.StillThere()) TabRemoval = null;
        NotifyTabs();
        foreach (var row in Welds) await row.ShowImagesAsync(client);
        foreach (var row in Taps) await row.ShowImagesAsync(client);
        foreach (var row in FinishingImages) await row.ShowAsync(client);
    }

    private void ClearTabs()
    {
        Welds.Clear();
        Taps.Clear();
        FinishingImages.Clear();
        SelectedWeld = null;
        SelectedTap = null;
        TabRemoval = null;
        NotifyTabs();
    }

    private void NotifyTabs()
    {
        foreach (var name in new[]
                 {
                     nameof(ShowNoWelds), nameof(ShowNoTaps), nameof(CanLinkWeld), nameof(CanLinkTap), nameof(CanAddFinishingImage),
                     nameof(CanAddSpec), nameof(CanAddWeldImage), nameof(CanAddTapImage), nameof(WeldUsedByText), nameof(TapUsedByText),
                 })
            OnPropertyChanged(name);
    }

    // Weld tab ---------------------------------------------------------------------------------------------------------

    /// <summary>Links the chosen weld profile to the part at the typed sequence, and selects it.</summary>
    [RelayCommand]
    private async Task LinkWeldAsync()
    {
        var choice = NewWeldProfile;
        await OnPartAsync(async (client, part) =>
        {
            if (choice is null) throw new ServerRefusedException("Select a weld profile.", ErrorCodes.ValidationFailed, null);
            var result = await client.LinkWeldProfileAsync(part.Id, new NewWeldLink(choice.Id, CutSheetEntryPage.Number(NewWeldSequence)));
            NewWeldProfile = null;
            NewWeldSequence = "";
            return (result, $"Weld profile {choice.Id} is on part {part.ProductId}.");
        });
        if (choice is not null && Welds.FirstOrDefault(w => w.Data.WeldProfileId == choice.Id) is { } linked) SelectedWeld = linked;
    }

    internal Task SaveWeldLinkAsync(WeldLinkRow row) => OnPartAsync(async (client, part) =>
        (await client.EditWeldLinkAsync(part.Id, row.Id, new LinkEdit(row.BaseVersion, CutSheetEntryPage.Number(row.SequenceText))),
            $"Weld profile {row.Data.WeldProfileId} is number {row.SequenceText.Trim()} in the order."), row.Accept, row.Rebase);

    internal void AskRemove(WeldLinkRow row) => Ask(new PendingRemoval(
        $"Remove weld profile {row.Data.WeldProfileId} from part {Part?.ProductId}? The profile, its specifications and images stay.",
        () => Welds.Contains(row),
        async (client, part) => (await client.UnlinkWeldProfileAsync(part.Id, row.Id, row.Data.Version),
            $"Weld profile {row.Data.WeldProfileId} is no longer on part {part.ProductId}.")));

    [RelayCommand]
    private Task AddSpecAsync()
    {
        if (SelectedWeld is not { } weld || !TryMoney(NewSpecAmperage, "amperage", out var amperage)) return Task.CompletedTask;
        return OnPartAsync(async (client, part) =>
        {
            var result = await client.AddWeldSpecAsync(part.Id, weld.Id, new NewWeldSpec(NewSpecWelder, amperage, NewSpecWire, NewSpecGas));
            (NewSpecWelder, NewSpecAmperage, NewSpecWire, NewSpecGas) = (null, "", "", "");
            return (result, $"The specification is in weld profile {weld.Data.WeldProfileId}.");
        });
    }

    internal Task SaveSpecAsync(WeldLinkRow weld, WeldSpecRow row)
    {
        if (!TryMoney(row.AmperageText, "amperage", out var amperage)) return Task.CompletedTask;
        return OnPartAsync(async (client, part) =>
            (await client.EditWeldSpecAsync(part.Id, weld.Id, row.Id, new WeldSpecEdit(row.Data.Version, row.WelderText, amperage, row.WireText, row.GasText)),
                $"The specification of weld profile {weld.Data.WeldProfileId} is saved."), row.Accept, row.Rebase);
    }

    internal void AskRemove(WeldLinkRow weld, WeldSpecRow row) => Ask(new PendingRemoval(
        $"Remove the specification {row.Data.WelderId} {Amperage(row.Data.Amperage)} A from weld profile {weld.Data.WeldProfileId}? Each part with this profile loses it.",
        () => weld.Specs.Contains(row) && Welds.Contains(weld),
        async (client, part) => (await client.RemoveWeldSpecAsync(part.Id, weld.Id, row.Id, row.Data.Version),
            $"The specification is removed from weld profile {weld.Data.WeldProfileId}.")));

    [RelayCommand]
    private Task AddWeldImageAsync() => SelectedWeld is { } weld
        ? AddImageAsync((client, part, file) => client.AddWeldImageAsync(part.Id, weld.Id, new NewImage(file)), $"weld profile {weld.Data.WeldProfileId}")
        : Task.CompletedTask;

    internal void AskRemoveImage(WeldLinkRow weld, ImageRow image) => Ask(new PendingRemoval(
        $"Remove image {weld.Images.IndexOf(image) + 1} from weld profile {weld.Data.WeldProfileId}? Each part with this profile loses it.",
        () => weld.Images.Contains(image) && Welds.Contains(weld),
        async (client, part) => (await client.RemoveWeldImageAsync(part.Id, weld.Id, image.Id, image.Data.Version),
            $"The image is removed from weld profile {weld.Data.WeldProfileId}.")));

    // Tap tab ----------------------------------------------------------------------------------------------------------

    [RelayCommand]
    private async Task LinkTapAsync()
    {
        var choice = NewTapTooling;
        await OnPartAsync(async (client, part) =>
        {
            if (choice is null) throw new ServerRefusedException("Select a tap tooling.", ErrorCodes.ValidationFailed, null);
            var result = await client.LinkTapToolingAsync(part.Id, new NewTapLink(choice.Id, CutSheetEntryPage.Number(NewTapSequence)));
            NewTapTooling = null;
            NewTapSequence = "";
            return (result, $"Tap tooling {choice.Id} is on part {part.ProductId}.");
        });
        if (choice is not null && Taps.FirstOrDefault(t => t.Data.TapToolingId == choice.Id) is { } linked) SelectedTap = linked;
    }

    internal Task SaveTapLinkAsync(TapLinkRow row) => OnPartAsync(async (client, part) =>
        (await client.EditTapLinkAsync(part.Id, row.Id, new LinkEdit(row.BaseVersion, CutSheetEntryPage.Number(row.SequenceText))),
            $"Tap tooling {row.Data.TapToolingId} is number {row.SequenceText.Trim()} in the order."), row.Accept, row.Rebase);

    /// <summary>BR-PROD-05: the question says that the tooling stays. Only the link of this part goes.</summary>
    internal void AskRemove(TapLinkRow row) => Ask(new PendingRemoval(
        $"Remove tap tooling {row.Data.TapToolingId} from part {Part?.ProductId}? The tooling and its images stay for the other parts.",
        () => Taps.Contains(row),
        async (client, part) => (await client.UnlinkTapToolingAsync(part.Id, row.Id, row.Data.Version),
            $"Tap tooling {row.Data.TapToolingId} is no longer on part {part.ProductId}. The tooling stays.")));

    [RelayCommand]
    private Task AddTapImageAsync() => SelectedTap is { } tap
        ? AddImageAsync((client, part, file) => client.AddTapImageAsync(part.Id, tap.Id, new NewImage(file)), $"tap tooling {tap.Data.TapToolingId}")
        : Task.CompletedTask;

    internal void AskRemoveImage(TapLinkRow tap, ImageRow image) => Ask(new PendingRemoval(
        $"Remove image {tap.Images.IndexOf(image) + 1} from tap tooling {tap.Data.TapToolingId}? Each part with this tooling loses it.",
        () => tap.Images.Contains(image) && Taps.Contains(tap),
        async (client, part) => (await client.RemoveTapImageAsync(part.Id, tap.Id, image.Id, image.Data.Version),
            $"The image is removed from tap tooling {tap.Data.TapToolingId}.")));

    // Finishing tab ----------------------------------------------------------------------------------------------------

    [RelayCommand]
    private Task AddFinishingImageAsync() =>
        AddImageAsync((client, part, file) => client.AddFinishingImageAsync(part.Id, new NewImage(file)), $"the finishing of part {Part?.ProductId}");

    internal void AskRemoveFinishing(ImageRow image) => Ask(new PendingRemoval(
        $"Remove finishing image {FinishingImages.IndexOf(image) + 1} from part {Part?.ProductId}?",
        () => FinishingImages.Contains(image),
        async (client, part) => (await client.RemoveFinishingImageAsync(part.Id, image.Id, image.Data.Version),
            $"The finishing image is removed from part {part.ProductId}.")));

    // Shared -----------------------------------------------------------------------------------------------------------

    /// <summary>Opens the file dialog, uploads the image and adds it. Cancel in the file dialog adds nothing.</summary>
    private async Task AddImageAsync(Func<ShopClient, ProductDetail, long, Task<ProductDetail>> add, string where)
    {
        if (ImagePicker is not { } picker || !HasPart || IsWorking) return;
        var image = await picker.PickAsync();
        if (image is null) return;
        await OnPartAsync(async (client, part) =>
        {
            var file = await client.UploadImageAsync(image.Name, image.Content);
            return (await add(client, part, file.FileId), $"The image {image.Name} is in {where}.");
        });
    }

    private void Ask(PendingRemoval removal)
    {
        SheetToRemove = null;
        StepToRemove = null;
        Message = null;
        TabRemoval = removal;
    }

    internal static string Amperage(decimal? value) => value?.ToString("0.##", CultureInfo.CurrentCulture) ?? "";
}

/// <summary>A removal that waits for an answer. StillThere is false when a different client removed the row first.</summary>
public record PendingRemoval(string Question, Func<bool> StillThere, Func<ShopClient, ProductDetail, Task<(ProductDetail Part, string Done)>> Run);

/// <summary>A row with a place in the order of the part: the sequence can be typed; Save sends it with the version of the link.</summary>
public abstract partial class LinkRow : ObservableObject, IRow
{
    public abstract long Id { get; }
    protected abstract int? Sequence { get; }
    protected abstract int Version { get; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsChanged), nameof(CanRemove))]
    public partial string SequenceText { get; set; } = "";

    /// <summary>
    /// The row of the server that the typed text started from. A change by another client does not move it while text is
    /// typed, so Save sends this version and gets the 409 stale_version, as the form of the part does.
    /// </summary>
    private (int Version, int? Sequence) _base;

    /// <summary>The version that Save sends.</summary>
    internal int BaseVersion => _base.Version;

    public bool IsChanged => SequenceText.Trim() != Text(_base.Sequence);
    public abstract bool CanEdit { get; }
    public bool CanRemove => CanRemoveLink && !IsChanged;
    protected abstract bool CanRemoveLink { get; }

    private bool _rebase;

    /// <summary>Takes the data of the server. Typed text stays after a stale version (Rebase) and while it is not saved.</summary>
    protected void Take(Action setData)
    {
        if (_rebase)
        {
            _rebase = false;
            var typed = SequenceText;
            setData();
            _base = (Version, Sequence);
            SequenceText = typed;
        }
        else if (_base == default || !IsChanged)
        {
            setData();
            Undo();
        }
        else setData(); // the typed text stays on the version it started from
        OnPropertyChanged(nameof(IsChanged));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanRemove));
    }

    internal void Accept() => Undo();
    internal void Rebase() => _rebase = true;

    [RelayCommand]
    private void Undo()
    {
        _base = (Version, Sequence);
        SequenceText = Text(Sequence);
        OnPropertyChanged(nameof(IsChanged));
        OnPropertyChanged(nameof(CanRemove));
    }

    private static string Text(int? sequence) => sequence?.ToString(CultureInfo.InvariantCulture) ?? "";
}

/// <summary>A weld profile of the part with the specs and images of the profile.</summary>
public partial class WeldLinkRow : LinkRow
{
    private readonly PartEntryPage _page;

    public WeldLinkRow(PartEntryPage page, WeldLink data)
    {
        _page = page;
        Data = data;
        Update(data);
    }

    [ObservableProperty] public partial WeldLink Data { get; private set; }

    public override long Id => Data.Id;
    protected override int? Sequence => Data.Sequence;
    protected override int Version => Data.Version;
    public override bool CanEdit => Data.AllowedActions.Contains(ProductActions.Edit);
    protected override bool CanRemoveLink => Data.AllowedActions.Contains(ProductActions.Remove);

    public ObservableCollection<WeldSpecRow> Specs { get; } = [];
    public ObservableCollection<ImageRow> Images { get; } = [];

    public bool ShowNoSpecs => Specs.Count == 0;
    public bool ShowNoImages => Images.Count == 0;

    internal void Update(WeldLink data)
    {
        Take(() => Data = data);
        PartEntryRows.Merge(Specs, data.Specs, s => s.Id, s => new WeldSpecRow(_page, this, s), (row, s) => row.Update(s));
        PartEntryRows.Merge(Images, data.Images, i => i.Id, i => new ImageRow(i, () => _page.AskRemoveImage(this, Images.First(r => r.Id == i.Id))),
            (row, i) => row.Update(i));
        OnPropertyChanged(nameof(ShowNoSpecs));
        OnPropertyChanged(nameof(ShowNoImages));
    }

    internal async Task ShowImagesAsync(ShopClient client)
    {
        foreach (var image in Images) await image.ShowAsync(client);
    }

    [RelayCommand] private Task SaveAsync() => _page.SaveWeldLinkAsync(this);
    [RelayCommand] private void AskRemove() => _page.AskRemove(this);
}

/// <summary>A tap tooling of the part with the description, the notes and the images of the tooling.</summary>
public partial class TapLinkRow : LinkRow
{
    private readonly PartEntryPage _page;

    public TapLinkRow(PartEntryPage page, TapLink data)
    {
        _page = page;
        Data = data;
        Update(data);
    }

    [ObservableProperty] public partial TapLink Data { get; private set; }

    public override long Id => Data.Id;
    protected override int? Sequence => Data.Sequence;
    protected override int Version => Data.Version;
    public override bool CanEdit => Data.AllowedActions.Contains(ProductActions.Edit);
    protected override bool CanRemoveLink => Data.AllowedActions.Contains(ProductActions.Remove);

    public ObservableCollection<ImageRow> Images { get; } = [];
    public bool ShowNoImages => Images.Count == 0;

    internal void Update(TapLink data)
    {
        Take(() => Data = data);
        PartEntryRows.Merge(Images, data.Images, i => i.Id, i => new ImageRow(i, () => _page.AskRemoveImage(this, Images.First(r => r.Id == i.Id))),
            (row, i) => row.Update(i));
        OnPropertyChanged(nameof(ShowNoImages));
    }

    internal async Task ShowImagesAsync(ShopClient client)
    {
        foreach (var image in Images) await image.ShowAsync(client);
    }

    [RelayCommand] private Task SaveAsync() => _page.SaveTapLinkAsync(this);
    [RelayCommand] private void AskRemove() => _page.AskRemove(this);
}

/// <summary>A specification of a weld profile: welder, amperage, wire and gas. Save sends them with the version of the row.</summary>
public partial class WeldSpecRow(PartEntryPage page, WeldLinkRow weld, WeldSpec data) : ObservableObject, IRow
{
    public long Id => Data.Id;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsChanged), nameof(CanEdit), nameof(CanRemove))]
    public partial WeldSpec Data { get; private set; } = data;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsChanged), nameof(CanRemove))] public partial string? WelderText { get; set; } = data.WelderId;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsChanged), nameof(CanRemove))] public partial string AmperageText { get; set; } = PartEntryPage.Amperage(data.Amperage);
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsChanged), nameof(CanRemove))] public partial string WireText { get; set; } = data.Wire ?? "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsChanged), nameof(CanRemove))] public partial string GasText { get; set; } = data.Gas ?? "";

    /// <summary>The welders of the list, for the picker of the row.</summary>
    public ObservableCollection<string> Welders => page.Welders;

    public bool IsChanged => WelderText != Data.WelderId || AmperageText.Trim() != PartEntryPage.Amperage(Data.Amperage)
        || WireText != (Data.Wire ?? "") || GasText != (Data.Gas ?? "");

    public bool CanEdit => Data.AllowedActions.Contains(ProductActions.Edit);
    public bool CanRemove => Data.AllowedActions.Contains(ProductActions.Remove) && !IsChanged;

    private bool _rebase;

    internal void Update(WeldSpec data)
    {
        if (_rebase)
        {
            _rebase = false;
            var typed = (WelderText, AmperageText, WireText, GasText);
            Data = data;
            (WelderText, AmperageText, WireText, GasText) = typed;
        }
        else if (!IsChanged)
        {
            Data = data;
            Undo();
        }
    }

    internal void Accept() => Undo();
    internal void Rebase() => _rebase = true;

    [RelayCommand] private Task SaveAsync() => page.SaveSpecAsync(weld, this);

    [RelayCommand]
    private void Undo()
    {
        WelderText = Data.WelderId;
        AmperageText = PartEntryPage.Amperage(Data.Amperage);
        WireText = Data.Wire ?? "";
        GasText = Data.Gas ?? "";
    }

    [RelayCommand] private void AskRemove() => page.AskRemove(weld, this);
}

/// <summary>An image of a weld profile, a tap tooling or the finishing of the part. It is added or removed, not edited.</summary>
public partial class ImageRow(ProfileImage data, Action askRemove) : ObservableObject, IRow
{
    public long Id => Data.Id;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanRemove))] public partial ProfileImage Data { get; private set; } = data;

    public StoredImage Image { get; } = new();

    public bool CanRemove => Data.AllowedActions.Contains(ProductActions.Remove);

    internal void Update(ProfileImage data) => Data = data;

    internal Task ShowAsync(ShopClient client) => Image.ShowAsync(client, Data.FileId);

    [RelayCommand] private void AskRemove() => askRemove();
}

/// <summary>The merge of the rows of a list, shared by the page and the rows that have lists of their own.</summary>
internal static class PartEntryRows
{
    /// <summary>The rows keep their objects, so a row with typed text keeps the text and the focus.</summary>
    public static void Merge<TRow, TData>(ObservableCollection<TRow> rows, IReadOnlyList<TData> data, Func<TData, long> id,
        Func<TData, TRow> create, Action<TRow, TData> update) where TRow : IRow
    {
        var existing = rows.ToDictionary(r => r.Id);
        for (var i = 0; i < data.Count; i++)
        {
            if (existing.TryGetValue(id(data[i]), out var row))
            {
                update(row, data[i]);
                var at = rows.IndexOf(row);
                if (at != i) rows.Move(at, i);
            }
            else rows.Insert(i, create(data[i]));
        }
        while (rows.Count > data.Count) rows.RemoveAt(rows.Count - 1);
    }
}
