using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using BadIdea.Client.Records;
using BadIdea.Client.Shared;
using BadIdea.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client.Pages;

/// <summary>
/// UI-03 Part Entry: find, make and edit parts with their cost, price, image and routing (OP-PROD-01), the cut sheets
/// that carry the part (Laser tab), the brake profile with its step images (Brake tab, OP-PROD-02) and the blast
/// profile (Blast tab, OP-PROD-03). New and Edit of a profile open a dialog (UI-04, UI-05) on exactly the profile of
/// this part (D-08). The Weld, Tap and Finishing tabs come with #5.
/// The fields of the part are a form: typed text stays until Save or Undo, also when a change of a different client
/// arrives. Save sends the version that the form is based on, and the server refuses an old one.
/// </summary>
public partial class PartEntryPage : Page
{
    public const int LaserTab = 0, BrakeTab = 1, WeldTab = 2, BlastTab = 3, TapTab = 4, FinishingTab = 5;

    private readonly SemaphoreSlim _refreshLock = new(1);

    /// <summary>The part as the form read it: its version goes with Save, and Undo goes back to its values.</summary>
    private ProductDetail? _base;

    /// <summary>True while the page sets a picker itself: only a choice of the person sends a command.</summary>
    private bool _filling;

    /// <summary>
    /// Counts the commands that started. A read of the part that started before or during a command can be older than
    /// the answer of the command: the page drops it. The answer of the command, or its change event, shows the part.
    /// </summary>
    private int _commands;

    public PartEntryPage(MainViewModel shell) : base(shell, PageKeys.PartEntry)
    {
        Parts.Filter = MatchesFilters;
        Parts.ClearingFilters += ClearFilterFields;
        Parts.SelectionChanged += OnPartSelectionChanged;
        shell.PropertyChanged += OnShellChanged;
        Sheets.CollectionChanged += (_, _) => OnPropertyChanged(nameof(ShowNoSheets));
        Steps.CollectionChanged += (_, _) => OnPropertyChanged(nameof(ShowNoSteps));
        Welds.CollectionChanged += (_, _) => OnPropertyChanged(nameof(ShowNoWelds));
        Taps.CollectionChanged += (_, _) => OnPropertyChanged(nameof(ShowNoTaps));
    }

    public override string Title => "Part Entry";
    public override IReadOnlySet<string> Scopes { get; } = new HashSet<string> { ProductApi.Scope, CutSheetApi.Scope };

    // Filters and list -----------------------------------------------------------------------------------------------

    [ObservableProperty] public partial string FilterDescription { get; set; } = "";
    [ObservableProperty] public partial string FilterProductId { get; set; } = "";

    public RecordList<ProductRow> Parts { get; } = new(row => row.Id,
        new("Product ID", row => row.ProductId),
        new("Description", row => row.Description),
        new("Processes", row => string.Join(", ", row.Processes)))
    {
        NoRecordsText = "No parts match.",
    };

    // The values of the pickers ---------------------------------------------------------------------------------------

    /// <summary>The brake profiles, with "(none)" first: a part may have no brake profile.</summary>
    public ObservableCollection<Choice> BrakeProfiles { get; } = [];
    public ObservableCollection<Choice> BlastProfiles { get; } = [];
    public ObservableCollection<SheetChoice> CutSheets { get; } = [];

    // The part -------------------------------------------------------------------------------------------------------

    /// <summary>The part as the server gave it last. Null for no part or a new one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPart), nameof(ShowForm), nameof(ShowNoSheets), nameof(ShowNoSteps), nameof(HasBrake), nameof(HasBlast),
        nameof(BrakeText), nameof(BlastText), nameof(BrakeUsedByText), nameof(BlastUsedByText))]
    public partial ProductDetail? Part { get; private set; }

    /// <summary>The form is for a new part: the id can be typed, and the tabs wait for the first Save.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPart), nameof(ShowForm), nameof(ShowNoSheets), nameof(ShowNoSteps), nameof(IsIdReadOnly))]
    public partial bool IsNew { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDirty))] public partial string EditProductId { get; set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDirty))] public partial string EditDescription { get; set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDirty))] public partial string EditCost { get; set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDirty))] public partial string EditPrice { get; set; } = "";

    /// <summary>The check boxes of the routing (BR-PROD-02), in the fixed order. Laser has none: it is always first.</summary>
    public ObservableCollection<RoutingOption> Routing { get; } = [];

    public StoredImage PartImage { get; } = new();

    /// <summary>The page gets the system file dialog from its view. A test can give its own.</summary>
    public IImagePicker? ImagePicker { get; set; }

    [ObservableProperty] public partial int SelectedTab { get; set; }

    // Laser tab: the cut sheets that carry the part, and the parts and the image of the selected one.
    public ObservableCollection<PartSheetRow> Sheets { get; } = [];

    [ObservableProperty] public partial PartSheetRow? SelectedSheetRow { get; set; }

    /// <summary>The selected cut sheet, with its parts (portal 204) and its image (portal 336).</summary>
    [ObservableProperty] public partial CutSheetDetail? SelectedSheet { get; private set; }

    public StoredImage SheetImage { get; } = new();
    [ObservableProperty] public partial string NewSheetQuantity { get; set; } = "";
    [ObservableProperty] public partial SheetChoice? NewSheet { get; set; }

    // Brake tab
    [ObservableProperty] public partial Choice? SelectedBrakeProfile { get; set; }
    public ObservableCollection<BrakeStepRow> Steps { get; } = [];
    [ObservableProperty] public partial string NewStepNumber { get; set; } = "";
    [ObservableProperty] public partial string NewStepDescription { get; set; } = "";

    // Blast tab
    [ObservableProperty] public partial Choice? SelectedBlastProfile { get; set; }

    /// <summary>The open dialog of a brake or blast profile (UI-04, UI-05), else null. The page behind it waits.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDialogOpen), nameof(IsPageEnabled))]
    public partial ProfileDialog? Dialog { get; private set; }

    public bool IsDialogOpen => Dialog is not null;
    public bool IsPageEnabled => Dialog is null;

    // Questions before a removal
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsAsking), nameof(StripText), nameof(IsStripWarning))]
    public partial PartSheetRow? SheetToRemove { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsAsking), nameof(StripText), nameof(IsStripWarning))]
    public partial BrakeStepRow? StepToRemove { get; private set; }

    public bool IsAsking => SheetToRemove is not null || StepToRemove is not null || TabRemoval is not null;

    /// <summary>One strip below the form: the question before a removal, else the result of the last command.</summary>
    public string? StripText => RemovalQuestion ?? Message;

    public bool IsStripWarning => IsAsking || IsMessageRefusal;

    public string? RemovalQuestion =>
        SheetToRemove is { } sheet ? $"Remove {Part?.ProductId} from cut sheet {sheet.Data.CutSheetId}? The program files of the sheet stay."
        : StepToRemove is { } step ? $"Remove step {step.Data.Step} from brake profile {Part?.Brake?.BrakeProfileId}? Each part with this profile loses the step."
        : TabRemoval?.Question;

    // Result of the last command
    [ObservableProperty, NotifyPropertyChangedFor(nameof(StripText))] public partial string? Message { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsStripWarning))] public partial bool IsMessageRefusal { get; set; }

    /// <summary>A different client saved the part first. The typed text stays; Reload shows the other change.</summary>
    [ObservableProperty] public partial bool IsConflict { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanAct))] public partial bool IsWorking { get; set; }

    public bool CanAct => Shell.IsConnected && !IsWorking;
    public bool HasPart => Part is not null && !IsNew;
    public bool ShowForm => Part is not null || IsNew;
    public bool IsIdReadOnly => !IsNew;
    public bool ShowNoSheets => HasPart && Sheets.Count == 0;
    public bool ShowNoSteps => HasBrake && Steps.Count == 0;
    public bool HasBrake => HasPart && Part!.Brake is not null;
    public bool HasBlast => HasPart && Part!.Blast is not null;
    public bool CanEdit => IsNew || Allows(ProductActions.Edit);
    public bool CanAddToSheet => Allows(ProductActions.AddToSheet);
    public bool CanAddStep => Allows(ProductActions.AddStep);
    public bool CanNewBrake => Allows(ProductActions.NewBrakeProfile) && !IsDirty;
    public bool CanEditBrake => Allows(ProductActions.EditBrakeProfile);
    public bool CanNewBlast => Allows(ProductActions.NewBlastProfile) && !IsDirty;
    public bool CanEditBlast => Allows(ProductActions.EditBlastProfile);

    /// <summary>
    /// Not while the form has typed text: a new image or profile changes the version of the part that the form will
    /// save with.
    /// </summary>
    public bool CanSetImage => Allows(ProductActions.SetImage) && !IsDirty;
    public bool CanSetBrake => Allows(ProductActions.SetBrakeProfile) && !IsDirty;
    public bool CanSetBlast => Allows(ProductActions.SetBlastProfile) && !IsDirty;
    public bool CanStartNew => !IsNew && !IsDirty;

    public string? BrakeText => Part?.Brake is { } brake ? ProfileText(brake.Description, brake.BrakeCost) : null;
    public string? BlastText => Part?.Blast is { } blast ? ProfileText(blast.Description, blast.BlastCost) : null;
    public string? BrakeUsedByText => UsedByText(Part?.Brake?.UsedBy);
    public string? BlastUsedByText => UsedByText(Part?.Blast?.UsedBy);

    private string? UsedByText(IReadOnlyList<string>? usedBy) => usedBy?.Where(p => p != Part?.ProductId).ToList() is { Count: > 0 } others
        ? $"Also used by {string.Join(", ", others)}. A change shows on each of them."
        : null;

    private static string ProfileText(string? description, decimal? cost) =>
        $"{description ?? "(no description)"} · Cost {(cost is { } value ? value.ToString("0.00", CultureInfo.CurrentCulture) : "none")}";

    /// <summary>The form differs from the part it is based on.</summary>
    public bool IsDirty => IsNew || _base is { } part
        && (EditDescription != Text(part.Description) || EditCost != Money(part.UnitCost) || EditPrice != Money(part.UnitPrice)
            || EditFinishingNotes != Text(part.FinishingNotes) || !CheckedProcesses().SequenceEqual(part.Processes));

    private bool Allows(string action) => HasPart && Part!.AllowedActions.Contains(action);

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsConnected)) OnPropertyChanged(nameof(CanAct));
    }

    partial void OnEditDescriptionChanged(string value) => NotifyForm();
    partial void OnEditCostChanged(string value) => NotifyForm();
    partial void OnEditPriceChanged(string value) => NotifyForm();
    internal void OnRoutingChanged() => NotifyForm();

    // Reading --------------------------------------------------------------------------------------------------------

    public override void OnServerChanged()
    {
        Parts.Clear();
        BrakeProfiles.Clear();
        BlastProfiles.Clear();
        CutSheets.Clear();
        WeldProfiles.Clear();
        TapToolingChoices.Clear();
        Welders.Clear();
        Routing.Clear();
        IsNew = false;
        Dialog = null;
        ClearPart();
    }

    /// <summary>Reads the pickers, the list and the shown part again. The selection and the typed text stay.</summary>
    public override async Task RefreshAsync(ShopClient client)
    {
        await _refreshLock.WaitAsync();
        try
        {
            var choices = await client.ProductChoicesAsync();
            var rows = await client.ProductsAsync();
            if (client != Shell.Client) return;
            LoadChoices(choices);
            Parts.Load(rows);
            if (Part is { } part && !IsNew) await LoadPartAsync(client, part.Id);
            if (SelectedSheetRow is { } sheet && !IsNew) await ShowSelectedSheetAsync(client, sheet.Data.SheetId);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or ServerRefusedException)
        {
            Show($"Cannot read the parts: {e.Message}", refusal: true);
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private void LoadChoices(ProductChoices choices)
    {
        _filling = true;
        Replace(BrakeProfiles, [new Choice("", "(none)"), .. choices.BrakeProfiles]);
        Replace(BlastProfiles, [new Choice("", "(none)"), .. choices.BlastProfiles]);
        Replace(CutSheets, choices.CutSheets);
        LoadTabChoices(choices);
        if (!Routing.Select(r => r.Process).SequenceEqual(choices.Processes))
        {
            var checkedNow = CheckedProcesses();
            Routing.Clear();
            foreach (var process in choices.Processes) Routing.Add(new RoutingOption(this, process, checkedNow.Contains(process)));
        }
        SelectProfiles(Part);
        _filling = false;
    }

    private static void Replace<T>(ObservableCollection<T> target, IReadOnlyList<T> values)
    {
        if (target.SequenceEqual(values)) return;
        target.Clear();
        foreach (var value in values) target.Add(value);
    }

    private void OnPartSelectionChanged(ProductRow? row)
    {
        if (IsNew) return; // the person types a new part; the list does not take the form away
        if (row is null) ClearPart();
        else if (row.Id != Part?.Id)
        {
            Message = null;
            IsConflict = false;
            _ = SelectAsync(row.Id);
        }
    }

    private async Task SelectAsync(long id)
    {
        if (Shell.Client is not { } client) return;
        try
        {
            var part = await client.ProductAsync(id);
            if (client != Shell.Client || Parts.Selected?.Id != id || IsNew) return; // the person chose something else
            await ShowPartAsync(client, part, rebaseForm: true);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or ServerRefusedException)
        {
            Show($"Cannot read the part: {e.Message}", refusal: true);
        }
    }

    private async Task LoadPartAsync(ShopClient client, long id)
    {
        var (commands, working) = (_commands, IsWorking);
        var part = await client.ProductAsync(id);
        if (client == Shell.Client && Part?.Id == id && !IsNew && !working && commands == _commands && !IsWorking)
            await ShowPartAsync(client, part, rebaseForm: !IsDirty);
    }

    /// <summary>
    /// Shows the part. A different part fills the form. For the same part, the form takes the new values only with
    /// rebaseForm, and then only in the fields that the person did not change.
    /// </summary>
    private async Task ShowPartAsync(ShopClient client, ProductDetail part, bool rebaseForm)
    {
        var same = Part?.Id == part.Id && _base is not null;
        Part = part;
        if (!same)
        {
            FillForm(part);
            SelectedSheetRow = null;
        }
        else if (rebaseForm)
        {
            var before = _base!;
            _base = part;
            if (EditDescription == Text(before.Description)) EditDescription = Text(part.Description);
            if (EditCost == Money(before.UnitCost)) EditCost = Money(part.UnitCost);
            if (EditPrice == Money(before.UnitPrice)) EditPrice = Money(part.UnitPrice);
            if (EditFinishingNotes == Text(before.FinishingNotes)) EditFinishingNotes = Text(part.FinishingNotes);
            if (CheckedProcesses().SequenceEqual(before.Processes)) SetRouting(part.Processes);
        }
        _filling = true;
        SelectProfiles(part);
        _filling = false;
        Merge(Sheets, part.Sheets, s => s.Id, s => new PartSheetRow(this, s), (row, s) => row.Update(s));
        Merge(Steps, part.Brake?.Steps ?? [], s => s.Id, s => new BrakeStepRow(this, s), (row, s) => row.Update(s));
        foreach (var step in Steps) await step.Image.ShowAsync(client, step.Data.FileId);
        await ShowTabsAsync(client, part, same);
        if (SheetToRemove is { } sheet && !Sheets.Contains(sheet)) SheetToRemove = null;
        if (StepToRemove is { } removed && !Steps.Contains(removed)) StepToRemove = null;
        if (SelectedSheetRow is { } selected && !Sheets.Contains(selected)) SelectedSheetRow = null;
        Dialog?.Rebase(part);
        NotifyForm();
        await PartImage.ShowAsync(client, part.ImageFileId);
    }

    private void SelectProfiles(ProductDetail? part)
    {
        SelectedBrakeProfile = BrakeProfiles.FirstOrDefault(b => b.Id == (part?.Brake?.BrakeProfileId ?? ""));
        SelectedBlastProfile = BlastProfiles.FirstOrDefault(b => b.Id == (part?.Blast?.BlastProfileId ?? ""));
    }

    private void FillForm(ProductDetail? part)
    {
        _base = part;
        EditProductId = part?.ProductId ?? "";
        EditDescription = Text(part?.Description);
        EditCost = Money(part?.UnitCost);
        EditPrice = Money(part?.UnitPrice);
        EditFinishingNotes = Text(part?.FinishingNotes);
        SetRouting(part?.Processes ?? []);
        NotifyForm();
    }

    private void SetRouting(IReadOnlyList<string> processes)
    {
        foreach (var option in Routing) option.SetChecked(processes.Contains(option.Process));
    }

    private List<string> CheckedProcesses() => Routing.Where(r => r.IsChecked).Select(r => r.Process).ToList();

    private void NotifyForm()
    {
        foreach (var name in new[]
                 {
                     nameof(IsDirty), nameof(CanSetImage), nameof(CanStartNew), nameof(CanEdit), nameof(CanAddToSheet), nameof(CanAddStep),
                     nameof(CanSetBrake), nameof(CanSetBlast), nameof(CanNewBrake), nameof(CanEditBrake), nameof(CanNewBlast), nameof(CanEditBlast),
                     nameof(HasBrake), nameof(HasBlast), nameof(ShowNoSteps), nameof(ShowNoSheets), nameof(RemovalQuestion), nameof(StripText),
                 })
            OnPropertyChanged(name);
    }

    private static void Merge<TRow, TData>(ObservableCollection<TRow> rows, IReadOnlyList<TData> data, Func<TData, long> id,
        Func<TData, TRow> create, Action<TRow, TData> update) where TRow : IRow => PartEntryRows.Merge(rows, data, id, create, update);

    private void ClearPart()
    {
        Part = null;
        FillForm(null);
        Sheets.Clear();
        Steps.Clear();
        ClearTabs();
        SelectedSheetRow = null;
        SheetToRemove = null;
        StepToRemove = null;
        PartImage.Clear();
        _filling = true;
        SelectProfiles(null);
        _filling = false;
        Message = null;
        IsConflict = false;
    }

    // Laser tab: the selected cut sheet ------------------------------------------------------------------------------

    partial void OnSelectedSheetRowChanged(PartSheetRow? value)
    {
        if (value is null)
        {
            SelectedSheet = null;
            SheetImage.Clear();
        }
        else if (Shell.Client is { } client) _ = ShowSelectedSheetAsync(client, value.Data.SheetId);
    }

    private async Task ShowSelectedSheetAsync(ShopClient client, long sheetId)
    {
        try
        {
            var sheet = await client.CutSheetAsync(sheetId);
            if (SelectedSheetRow?.Data.SheetId != sheetId) return;
            SelectedSheet = sheet;
            await SheetImage.ShowAsync(client, sheet.ImageFileId);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or ServerRefusedException)
        {
            Show($"Cannot read the cut sheet: {e.Message}", refusal: true);
        }
    }

    // The part: new, save, undo, reload, image -----------------------------------------------------------------------

    [RelayCommand]
    private void StartNew()
    {
        if (IsNew) return;
        IsNew = true;
        ClearPart();
        Parts.Selected = null;
        SelectedTab = LaserTab;
    }

    [RelayCommand]
    private void CancelNew()
    {
        if (!IsNew) return;
        IsNew = false;
        ClearPart();
        Parts.Refilter(); // the list selects a part again, and the form shows it
        if (Parts.Selected is { } row && Part is null) _ = SelectAsync(row.Id);
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (Shell.Client is not { } client || IsWorking) return;
        if (!TryMoney(EditCost, "cost", out var cost) || !TryMoney(EditPrice, "price", out var price)) return;
        if (IsNew)
        {
            await RunAsync(async () =>
            {
                var created = await client.CreateProductAsync(new NewProduct(EditProductId, EditDescription, cost, price, CheckedProcesses()));
                IsNew = false;
                Part = null;
                await ShowPartAsync(client, created, rebaseForm: true);
                await RefreshAsync(client);
                Parts.Selected = Parts.Items.FirstOrDefault(r => r.Id == created.Id);
                return $"Part {created.ProductId} is saved.";
            });
            return;
        }
        if (Part is not { } part || _base is not { } form) return;
        await RunAsync(async () =>
        {
            var saved = await client.EditProductAsync(part.Id, new ProductEdit(form.Version, EditDescription, cost, price, CheckedProcesses(), EditFinishingNotes));
            FillForm(saved);
            await ShowPartAsync(client, saved, rebaseForm: true);
            return $"Part {saved.ProductId} is saved.";
        }, TypedText.Form);
    }

    /// <summary>Back to the values of the part that the form is based on.</summary>
    [RelayCommand]
    private void Undo()
    {
        FillForm(_base);
        IsConflict = false;
        Message = null;
    }

    /// <summary>After a conflict: the typed text goes, and the form shows the part as it is now.</summary>
    [RelayCommand]
    private async Task ReloadAsync()
    {
        IsConflict = false;
        Message = null;
        if (Shell.Client is not { } client || Part is not { } part) return;
        try
        {
            var now = await client.ProductAsync(part.Id);
            FillForm(now);
            await ShowPartAsync(client, now, rebaseForm: true);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or ServerRefusedException)
        {
            Show($"Cannot read the part: {e.Message}", refusal: true);
        }
    }

    /// <summary>Opens the file dialog, uploads the image and makes it the image of the part. The old image stays on the server.</summary>
    [RelayCommand]
    private async Task ChangeImageAsync()
    {
        if (ImagePicker is not { } picker || !HasPart || IsWorking) return;
        var image = await picker.PickAsync();
        if (image is null) return;
        await OnPartAsync(async (client, part) =>
        {
            var file = await client.UploadImageAsync(image.Name, image.Content);
            return (await client.SetProductImageAsync(part.Id, new ProductImageEdit(part.Version, file.FileId)),
                $"The image {image.Name} is now the image of part {part.ProductId}.");
        });
    }

    // Laser tab: the part on cut sheets (the cut sheet routes of #3) -------------------------------------------------

    [RelayCommand]
    private Task AddToSheetAsync() => OnPartAsync(async (client, part) =>
    {
        if (NewSheet is not { } sheet) throw new ServerRefusedException("Select a cut sheet.", ErrorCodes.ValidationFailed, null);
        await client.AddCutSheetPartAsync(sheet.Id, new NewCutSheetPart(part.ProductId, CutSheetEntryPage.Number(NewSheetQuantity)));
        NewSheet = null;
        NewSheetQuantity = "";
        return (await client.ProductAsync(part.Id), $"Part {part.ProductId} is on cut sheet {sheet.CutSheetId}.");
    });

    internal Task SaveSheetAsync(PartSheetRow row) => OnPartAsync(async (client, part) =>
    {
        await client.EditCutSheetPartAsync(row.Data.SheetId, row.Id, new CutSheetPartEdit(row.Data.Version, CutSheetEntryPage.Number(row.QuantityText)));
        return (await client.ProductAsync(part.Id), $"The quantity on cut sheet {row.Data.CutSheetId} is saved.");
    }, row.Accept, row.Rebase);

    internal void AskRemove(PartSheetRow row)
    {
        TabRemoval = null;
        StepToRemove = null;
        SheetToRemove = row;
        Message = null;
    }

    // Brake tab ------------------------------------------------------------------------------------------------------

    /// <summary>A profile that the person selects in the list becomes the profile of the part. No step moves (BR-PROD-04).</summary>
    partial void OnSelectedBrakeProfileChanged(Choice? value)
    {
        if (_filling || value is null || !HasPart || value.Id == (Part!.Brake?.BrakeProfileId ?? "")) return;
        _ = OnPartAsync(async (client, part) =>
            (await client.SetBrakeProfileAsync(part.Id, new ProfileLink(part.Version, ProfileKey(value))),
                value.Id == "" ? $"Part {part.ProductId} has no brake profile now." : $"Brake profile {value.Id} is now the brake profile of part {part.ProductId}."),
            onRefused: () => SelectProfilesLater());
    }

    partial void OnSelectedBlastProfileChanged(Choice? value)
    {
        if (_filling || value is null || !HasPart || value.Id == (Part!.Blast?.BlastProfileId ?? "")) return;
        _ = OnPartAsync(async (client, part) =>
            (await client.SetBlastProfileAsync(part.Id, new ProfileLink(part.Version, ProfileKey(value))),
                value.Id == "" ? $"Part {part.ProductId} has no blast profile now." : $"Blast profile {value.Id} is now the blast profile of part {part.ProductId}."),
            onRefused: () => SelectProfilesLater());
    }

    /// <summary>After a refused choice, the lists show the profiles that the part has.</summary>
    private void SelectProfilesLater()
    {
        _filling = true;
        SelectProfiles(Part);
        _filling = false;
    }

    /// <summary>Opens the file dialog and adds a step with that image to the brake profile of the part.</summary>
    [RelayCommand]
    private async Task AddStepAsync()
    {
        if (ImagePicker is not { } picker || !CanAddStep || IsWorking) return;
        var image = await picker.PickAsync();
        if (image is null) return;
        await OnPartAsync(async (client, part) =>
        {
            var file = await client.UploadImageAsync(image.Name, image.Content);
            var result = await client.AddBrakeStepAsync(part.Id, new NewBrakeStep(CutSheetEntryPage.Number(NewStepNumber), NewStepDescription, file.FileId));
            var step = NewStepNumber;
            NewStepNumber = "";
            NewStepDescription = "";
            return (result, $"Step {step} is in brake profile {result.Brake?.BrakeProfileId}.");
        });
    }

    internal Task SaveStepAsync(BrakeStepRow row) => OnPartAsync(async (client, part) =>
        (await client.EditBrakeStepAsync(part.Id, row.Id, new BrakeStepEdit(row.Data.Version, CutSheetEntryPage.Number(row.StepText), row.DescriptionText, row.Data.FileId)),
            $"Step {row.StepText} is saved."), row.Accept, row.Rebase);

    internal async Task ChangeStepImageAsync(BrakeStepRow row)
    {
        if (ImagePicker is not { } picker || IsWorking) return;
        var image = await picker.PickAsync();
        if (image is null) return;
        await OnPartAsync(async (client, part) =>
        {
            var file = await client.UploadImageAsync(image.Name, image.Content);
            return (await client.EditBrakeStepAsync(part.Id, row.Id, new BrakeStepEdit(row.Data.Version, row.Data.Step, row.Data.Description, file.FileId)),
                $"The image of step {row.Data.Step} is now {image.Name}.");
        });
    }

    internal void AskRemove(BrakeStepRow row)
    {
        TabRemoval = null;
        SheetToRemove = null;
        StepToRemove = row;
        Message = null;
    }

    [RelayCommand]
    private Task ConfirmRemoveAsync()
    {
        if (SheetToRemove is { } sheet)
            return OnPartAsync(async (client, part) =>
            {
                SheetToRemove = null;
                await client.RemoveCutSheetPartAsync(sheet.Data.SheetId, sheet.Id, sheet.Data.Version);
                return (await client.ProductAsync(part.Id), $"{part.ProductId} is no longer on cut sheet {sheet.Data.CutSheetId}. The program files stay.");
            });
        if (StepToRemove is { } step)
            return OnPartAsync(async (client, part) =>
            {
                StepToRemove = null;
                return (await client.RemoveBrakeStepAsync(part.Id, step.Id, step.Data.Version), $"Step {step.Data.Step} is removed.");
            });
        if (TabRemoval is { } removal)
            return OnPartAsync(async (client, part) =>
            {
                TabRemoval = null;
                return await removal.Run(client, part);
            });
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void CancelRemove()
    {
        SheetToRemove = null;
        StepToRemove = null;
        TabRemoval = null;
    }

    // The profile dialogs (UI-04, UI-05) -----------------------------------------------------------------------------

    [RelayCommand] private void NewBrakeProfile() => OpenDialog(ProfileKind.Brake, isNew: true);
    [RelayCommand] private void EditBrakeProfile() => OpenDialog(ProfileKind.Brake, isNew: false);
    [RelayCommand] private void NewBlastProfile() => OpenDialog(ProfileKind.Blast, isNew: true);
    [RelayCommand] private void EditBlastProfile() => OpenDialog(ProfileKind.Blast, isNew: false);

    private void OpenDialog(ProfileKind kind, bool isNew)
    {
        if (!HasPart || Dialog is not null) return;
        if (!isNew && (kind == ProfileKind.Brake ? Part!.Brake is null : Part!.Blast is null)) return;
        if (isNew && IsDirty) return;
        Message = null;
        CancelRemove();
        Dialog = new ProfileDialog(this, kind, isNew, Part!);
    }

    internal void CloseDialog() => Dialog = null;

    /// <summary>Save of the dialog: a new profile is set on the part in the same command (BR-PROD-03).</summary>
    internal async Task SaveDialogAsync(ProfileDialog dialog)
    {
        if (Shell.Client is not { } client || Part is not { } part || IsWorking) return;
        if (!TryMoney(dialog.CostText, dialog.CostName, out var cost, dialog)) return;
        IsWorking = true;
        _commands++;
        dialog.Message = null;
        try
        {
            var saved = (dialog.Kind, dialog.IsNewProfile) switch
            {
                (ProfileKind.Brake, true) => await client.NewBrakeProfileAsync(part.Id, new NewBrakeProfile(dialog.Version, dialog.IdText, dialog.DescriptionText, cost)),
                (ProfileKind.Brake, false) => await client.EditBrakeProfileAsync(part.Id, new BrakeProfileEdit(dialog.Version, dialog.DescriptionText, cost)),
                (ProfileKind.Blast, true) => await client.NewBlastProfileAsync(part.Id, new NewBlastProfile(dialog.Version, dialog.IdText, dialog.DescriptionText, cost)),
                _ => await client.EditBlastProfileAsync(part.Id, new BlastProfileEdit(dialog.Version, dialog.DescriptionText, cost)),
            };
            Dialog = null;
            await ShowPartAsync(client, saved, rebaseForm: !IsDirty);
            await RefreshChoicesAsync(client);
            Show(dialog.Kind == ProfileKind.Brake
                ? $"Brake profile {saved.Brake?.BrakeProfileId} is saved{(dialog.IsNewProfile ? $" and is the brake profile of part {saved.ProductId}" : "")}."
                : $"Blast profile {saved.Blast?.BlastProfileId} is saved{(dialog.IsNewProfile ? $" and is the blast profile of part {saved.ProductId}" : "")}.", refusal: false);
            SelectedTab = dialog.Kind == ProfileKind.Brake ? BrakeTab : BlastTab;
        }
        catch (ServerRefusedException e)
        {
            // The text in the dialog stays. After a stale version it is based on the data that is now on the server,
            // so that a second Save keeps it.
            var stale = e.Code == ErrorCodes.StaleVersion;
            if (e.CurrentAs<ProductDetail>() is { } current && current.Id == Part?.Id)
            {
                if (stale) dialog.RebaseOnNext();
                await ShowPartAsync(client, current, rebaseForm: !IsDirty);
            }
            dialog.Message = stale
                ? e.Message.Replace(" The screen now shows the new data; look at it and try again.", "") + " Your text stays: Save again to keep it, or Cancel."
                : e.Message;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            dialog.Message = $"No answer from the server: {e.Message}";
        }
        finally
        {
            IsWorking = false;
        }
    }

    private async Task RefreshChoicesAsync(ShopClient client)
    {
        try
        {
            LoadChoices(await client.ProductChoicesAsync());
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or ServerRefusedException)
        {
            // the next change event reads them again
        }
    }

    // Running commands -------------------------------------------------------------------------------------------------

    /// <summary>A command on the shown part. The answer is the part after the command, or the part as it is now after a refusal.</summary>
    /// <param name="onSaved">The row whose text was saved takes the data of the server again.</param>
    /// <param name="onStale">The row whose text was refused as stale keeps the text, on the version that is now on the server.</param>
    private Task OnPartAsync(Func<ShopClient, ProductDetail, Task<(ProductDetail Part, string Done)>> command, Action? onSaved = null,
        Action? onStale = null, Action? onRefused = null)
    {
        if (Shell.Client is not { } client || Part is not { } part || IsNew) return Task.CompletedTask;
        return RunAsync(async () =>
        {
            var (result, done) = await command(client, part);
            onSaved?.Invoke();
            await ShowPartAsync(client, result, rebaseForm: !IsDirty);
            return done;
        }, onStale is null ? TypedText.None : TypedText.Row, onStale, onRefused);
    }

    private enum TypedText { None, Form, Row }

    /// <summary>Runs a command and shows its result. A refusal shows the reason, and the data as it is now; typed text stays.</summary>
    private async Task RunAsync(Func<Task<string>> command, TypedText typedText = TypedText.None, Action? onStale = null, Action? onRefused = null)
    {
        if (Shell.Client is not { } client || IsWorking) return;
        IsWorking = true;
        _commands++;
        Message = null;
        IsConflict = false;
        try
        {
            Show(await command(), refusal: false);
        }
        catch (ServerRefusedException e)
        {
            Show(e.Message, refusal: true);
            var stale = e.Code == ErrorCodes.StaleVersion && typedText != TypedText.None;
            if (stale) onStale?.Invoke();
            if (e.CurrentAs<ProductDetail>() is { } current && current.Id == Part?.Id && !IsNew)
                await ShowPartAsync(client, current, rebaseForm: (stale && typedText == TypedText.Form) || !IsDirty);
            onRefused?.Invoke();
            if (stale)
            {
                IsConflict = typedText == TypedText.Form;
                Show(e.Message.Replace(" The screen now shows the new data; look at it and try again.", "")
                    + $" Your text stays: Save again to keep it, or {(IsConflict ? "Reload" : "Undo")}.", refusal: true);
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Show($"No answer from the server: {e.Message}", refusal: true);
            onRefused?.Invoke();
        }
        finally
        {
            IsWorking = false;
        }
    }

    private void Show(string text, bool refusal)
    {
        IsMessageRefusal = refusal;
        Message = text;
    }

    // Filters --------------------------------------------------------------------------------------------------------

    /// <summary>The screen as it was at the start: no filter, no quick find, the default order (script 81).</summary>
    [RelayCommand]
    private void Reset() => Parts.Reset();

    private bool MatchesFilters(ProductRow row) =>
        row.ProductId.Contains(FilterProductId.Trim(), StringComparison.CurrentCultureIgnoreCase)
        && (row.Description ?? "").Contains(FilterDescription.Trim(), StringComparison.CurrentCultureIgnoreCase);

    private void ClearFilterFields()
    {
        FilterDescription = "";
        FilterProductId = "";
    }

    partial void OnFilterDescriptionChanged(string value) => Parts.Refilter();
    partial void OnFilterProductIdChanged(string value) => Parts.Refilter();

    // Helpers ----------------------------------------------------------------------------------------------------------

    private static string? ProfileKey(Choice choice) => choice.Id == "" ? null : choice.Id;

    private static string Text(string? value) => value ?? "";

    internal static string Money(decimal? value) => value?.ToString(CultureInfo.CurrentCulture) ?? "";

    /// <summary>A typed amount, or empty. A text that is not a number stays in the field, and the message says so.</summary>
    private bool TryMoney(string text, string name, out decimal? value, ProfileDialog? dialog = null)
    {
        value = null;
        if (text.Trim() == "") return true;
        if (decimal.TryParse(text.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out var parsed))
        {
            value = parsed;
            return true;
        }
        var message = $"The {name} must be a number, for example 12.50.";
        if (dialog is not null) dialog.Message = message;
        else Show(message, refusal: true);
        return false;
    }
}

/// <summary>A check box of the routing.</summary>
public partial class RoutingOption(PartEntryPage page, string process, bool isChecked) : ObservableObject
{
    public string Process => process;

    [ObservableProperty] public partial bool IsChecked { get; set; } = isChecked;

    partial void OnIsCheckedChanged(bool value) => page.OnRoutingChanged();

    internal void SetChecked(bool value) => IsChecked = value;
}

/// <summary>The part on a cut sheet. The quantity can be typed; Save sends it with the version of the row.</summary>
public partial class PartSheetRow(PartEntryPage page, ProductSheet data) : ObservableObject, IRow
{
    public long Id => Data.Id;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsChanged), nameof(CanRemove))]
    public partial ProductSheet Data { get; private set; } = data;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsChanged), nameof(CanRemove))]
    public partial string QuantityText { get; set; } = data.Quantity?.ToString() ?? "";

    public bool IsChanged => QuantityText.Trim() != (Data.Quantity?.ToString() ?? "");
    public bool CanEdit => Data.AllowedActions.Contains(ProductActions.Edit);
    public bool CanRemove => Data.AllowedActions.Contains(ProductActions.Remove) && !IsChanged;

    private bool _rebase;

    internal void Update(ProductSheet data)
    {
        if (_rebase)
        {
            _rebase = false;
            var typed = QuantityText;
            Data = data;
            QuantityText = typed;
        }
        else if (!IsChanged)
        {
            Data = data;
            QuantityText = data.Quantity?.ToString() ?? "";
        }
    }

    internal void Accept() => Undo();
    internal void Rebase() => _rebase = true;

    [RelayCommand] private Task SaveAsync() => page.SaveSheetAsync(this);
    [RelayCommand] private void Undo() => QuantityText = Data.Quantity?.ToString() ?? "";
    [RelayCommand] private void AskRemove() => page.AskRemove(this);
}

/// <summary>A step of the brake profile: step number, description and image. Save sends them with the version of the row.</summary>
public partial class BrakeStepRow(PartEntryPage page, BrakeStep data) : ObservableObject, IRow
{
    public long Id => Data.Id;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsChanged), nameof(CanRemove), nameof(ImageName))]
    public partial BrakeStep Data { get; private set; } = data;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsChanged), nameof(CanRemove))]
    public partial string StepText { get; set; } = data.Step?.ToString() ?? "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsChanged), nameof(CanRemove))]
    public partial string DescriptionText { get; set; } = data.Description ?? "";

    public StoredImage Image { get; } = new();

    /// <summary>The text for a screen reader: the image shows the step.</summary>
    public string ImageName => $"Image of step {Data.Step}: {Data.Description}";

    public bool IsChanged => StepText.Trim() != (Data.Step?.ToString() ?? "") || DescriptionText != (Data.Description ?? "");
    public bool CanEdit => Data.AllowedActions.Contains(ProductActions.Edit);
    public bool CanRemove => Data.AllowedActions.Contains(ProductActions.Remove) && !IsChanged;

    private bool _rebase;

    internal void Update(BrakeStep data)
    {
        if (_rebase)
        {
            _rebase = false;
            var (step, description) = (StepText, DescriptionText);
            Data = data;
            (StepText, DescriptionText) = (step, description);
        }
        else if (!IsChanged)
        {
            Data = data;
            Undo();
        }
    }

    internal void Accept() => Undo();
    internal void Rebase() => _rebase = true;

    [RelayCommand] private Task SaveAsync() => page.SaveStepAsync(this);

    [RelayCommand]
    private void Undo()
    {
        StepText = Data.Step?.ToString() ?? "";
        DescriptionText = Data.Description ?? "";
    }

    [RelayCommand] private Task ChangeImageAsync() => page.ChangeStepImageAsync(this);
    [RelayCommand] private void AskRemove() => page.AskRemove(this);
}

public enum ProfileKind { Brake, Blast }

/// <summary>
/// UI-04 and UI-05: the dialog of the brake or blast profile of the part. New makes a profile and sets it on the part;
/// Edit changes the profile that the part has. Cancel and Esc ask first when there is typed text.
/// </summary>
public partial class ProfileDialog : ObservableObject
{
    private readonly PartEntryPage _page;
    private (string Id, string Description, string Cost) _base;
    private bool _rebaseOnNext;

    public ProfileDialog(PartEntryPage page, ProfileKind kind, bool isNew, ProductDetail part)
    {
        _page = page;
        Kind = kind;
        IsNewProfile = isNew;
        ProductId = part.ProductId;
        Take(part);
        (IdText, DescriptionText, CostText) = _base;
    }

    public ProfileKind Kind { get; }
    public bool IsNewProfile { get; }
    public string ProductId { get; }

    /// <summary>New: the version of the part. Edit: the version of the profile.</summary>
    public int Version { get; private set; }

    public string Name => Kind == ProfileKind.Brake ? "Brake" : "Blast";
    public string Title => IsNewProfile ? $"New {Name} Profile for {ProductId}" : $"Edit {Name} Profile {_base.Id}";
    public string IdLabel => $"{Name} Profile ID";
    public string CostLabel => $"{Name} Cost";
    public string CostName => $"{Name.ToLowerInvariant()} cost";
    public bool IsIdReadOnly => !IsNewProfile;

    /// <summary>The profile is shared: an edit shows on each part that has it.</summary>
    public string? SharedText { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDirty))] public partial string IdText { get; set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDirty))] public partial string DescriptionText { get; set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDirty))] public partial string CostText { get; set; } = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasMessage))] public partial string? Message { get; set; }
    public bool HasMessage => Message is not null;

    /// <summary>Cancel with typed text: the dialog asks before the text goes.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsEditing))] public partial bool IsAskingDiscard { get; private set; }
    public bool IsEditing => !IsAskingDiscard;

    public bool IsDirty => (IdText, DescriptionText, CostText) != _base;

    private void Take(ProductDetail part)
    {
        if (IsNewProfile)
        {
            Version = part.Version;
            _base = ("", "", "");
            return;
        }
        if (Kind == ProfileKind.Brake && part.Brake is { } brake)
        {
            Version = brake.Version;
            _base = (brake.BrakeProfileId, brake.Description ?? "", PartEntryPage.Money(brake.BrakeCost));
            SharedText = Shared(brake.UsedBy);
        }
        else if (Kind == ProfileKind.Blast && part.Blast is { } blast)
        {
            Version = blast.Version;
            _base = (blast.BlastProfileId, blast.Description ?? "", PartEntryPage.Money(blast.BlastCost));
            SharedText = Shared(blast.UsedBy);
        }
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(SharedText));
    }

    private string? Shared(IReadOnlyList<string> usedBy) => usedBy.Count > 1
        ? $"Parts {string.Join(", ", usedBy)} have this profile. A change shows on each of them."
        : null;

    /// <summary>The next data of the part is the base of the typed text: a second Save keeps it.</summary>
    internal void RebaseOnNext() => _rebaseOnNext = true;

    /// <summary>New data of the part arrived. The typed text stays; it is based on the new version only after a stale save.</summary>
    internal void Rebase(ProductDetail part)
    {
        if (!_rebaseOnNext) return;
        _rebaseOnNext = false;
        Take(part);
    }

    [RelayCommand] private Task SaveAsync() => _page.SaveDialogAsync(this);

    /// <summary>Cancel and Esc: with typed text, the dialog asks first.</summary>
    [RelayCommand]
    private void Cancel()
    {
        if (IsAskingDiscard) IsAskingDiscard = false; // Esc on the question: back to the text
        else if (IsDirty) IsAskingDiscard = true;
        else _page.CloseDialog();
    }

    [RelayCommand] private void Discard() => _page.CloseDialog();
    [RelayCommand] private void KeepEditing() => IsAskingDiscard = false;
}
