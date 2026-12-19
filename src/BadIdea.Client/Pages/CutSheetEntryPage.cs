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
/// UI-06 Cut Sheet Entry: find, make and edit cut sheets, with the material, the parts on the sheet with their
/// quantity, the laser program file for each laser, and the sheet image (OP-CUT-01, OP-CUT-02).
/// The fields of the sheet are a form: the text that a person typed stays until Save or Undo, also when a change of a
/// different client arrives. Save then sends the version that the form is based on, and the server refuses an old one.
/// </summary>
public partial class CutSheetEntryPage : Page
{
    private readonly SemaphoreSlim _refreshLock = new(1);

    /// <summary>The sheet as the form read it: its version goes with Save, and Undo goes back to its values.</summary>
    private CutSheetDetail? _base;

    public CutSheetEntryPage(MainViewModel shell) : base(shell, PageKeys.CutSheetEntry)
    {
        Sheets.Filter = MatchesFilters;
        Sheets.ClearingFilters += ClearFilterFields;
        Sheets.SelectionChanged += OnSheetSelectionChanged;
        shell.PropertyChanged += OnShellChanged;
        Parts.CollectionChanged += (_, _) => OnPropertyChanged(nameof(ShowNoParts));
        Files.CollectionChanged += (_, _) => OnPropertyChanged(nameof(ShowNoFiles));
    }

    public override string Title => "Cut Sheet Entry";
    public override IReadOnlySet<string> Scopes { get; } = new HashSet<string> { CutSheetApi.Scope };

    // Filters and list -----------------------------------------------------------------------------------------------

    [ObservableProperty] public partial string FilterCutSheetId { get; set; } = "";
    [ObservableProperty] public partial string FilterDescription { get; set; } = "";
    [ObservableProperty] public partial string FilterProduct { get; set; } = "";

    public RecordList<CutSheetRow> Sheets { get; } = new(row => row.Id,
        new("Cut Sheet ID", row => row.CutSheetId),
        new("Description", row => row.Description),
        new("Material", row => row.MaterialId),
        new("Parts", row => row.ProductIds.Count))
    {
        NoRecordsText = "No cut sheets.",
    };

    // The values of the pickers ---------------------------------------------------------------------------------------

    /// <summary>The materials, with "(none)" first: a sheet may have no material.</summary>
    public ObservableCollection<Choice> Materials { get; } = [];
    public ObservableCollection<Choice> Products { get; } = [];
    public ObservableCollection<string> Lasers { get; } = [];

    // The sheet ------------------------------------------------------------------------------------------------------

    /// <summary>The sheet as the server gave it last: its parts, files and image. Null for no sheet or a new one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSheet), nameof(ShowNoParts), nameof(ShowNoFiles), nameof(ShowForm), nameof(CanEdit), nameof(CanAddPart), nameof(CanAddFile), nameof(CanSetImage), nameof(IsDirty), nameof(CanStartNew))]
    public partial CutSheetDetail? Sheet { get; private set; }

    /// <summary>The form is for a new sheet: the id can be typed, and the parts and files wait for the first Save.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSheet), nameof(ShowNoParts), nameof(ShowNoFiles), nameof(ShowForm), nameof(CanEdit), nameof(CanAddPart), nameof(CanAddFile), nameof(CanSetImage), nameof(IsDirty), nameof(CanStartNew), nameof(IsIdReadOnly))]
    public partial bool IsNew { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDirty), nameof(CanSetImage), nameof(CanStartNew))]
    public partial string EditCutSheetId { get; set; } = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDirty), nameof(CanSetImage), nameof(CanStartNew))]
    public partial string EditDescription { get; set; } = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDirty), nameof(CanSetImage), nameof(CanStartNew), nameof(MaterialDescription))]
    public partial Choice? EditMaterial { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDirty), nameof(CanSetImage), nameof(CanStartNew))]
    public partial string EditNotes { get; set; } = "";

    public string? MaterialDescription => EditMaterial?.Description;

    public ObservableCollection<CutSheetPartRow> Parts { get; } = [];
    public ObservableCollection<ProgramFileRow> Files { get; } = [];
    public StoredImage SheetImage { get; } = new();

    /// <summary>The page gets the system file dialog from its view. A test can give its own.</summary>
    public IImagePicker? ImagePicker { get; set; }

    // New part and new program file
    [ObservableProperty] public partial string NewPartQuantity { get; set; } = "";
    [ObservableProperty] public partial Choice? NewPartProduct { get; set; }
    [ObservableProperty] public partial string? NewFileLaser { get; set; }
    [ObservableProperty] public partial string NewFileId { get; set; } = "";

    // Questions before a removal
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PartRemovalQuestion), nameof(IsAsking), nameof(StripText), nameof(IsStripWarning))]
    public partial CutSheetPartRow? PartToRemove { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(FileRemovalQuestion), nameof(IsAsking), nameof(StripText), nameof(IsStripWarning))]
    public partial ProgramFileRow? FileToRemove { get; private set; }

    public bool IsAsking => PartToRemove is not null || FileToRemove is not null;

    /// <summary>One strip below the form: the question before a removal, else the result of the last command.</summary>
    public string? StripText => PartRemovalQuestion ?? FileRemovalQuestion ?? Message;

    public bool IsStripWarning => IsAsking || IsMessageRefusal;

    public string? PartRemovalQuestion => PartToRemove is { } part
        ? $"Remove {part.Data.ProductId} from cut sheet {Sheet?.CutSheetId}? The program files of the sheet stay."
        : null;

    public string? FileRemovalQuestion => FileToRemove is { } file
        ? $"Remove the program file {file.Data.CutSheetFileId} for {file.Data.LaserId}? The parts and the other program files of the sheet stay."
        : null;

    // Result of the last command
    [ObservableProperty, NotifyPropertyChangedFor(nameof(StripText))] public partial string? Message { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsStripWarning))] public partial bool IsMessageRefusal { get; set; }

    /// <summary>A different client saved the sheet first. The typed text stays; Reload shows the other change.</summary>
    [ObservableProperty] public partial bool IsConflict { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanAct))] public partial bool IsWorking { get; set; }

    public bool CanAct => Shell.IsConnected && !IsWorking;
    public bool HasSheet => Sheet is not null && !IsNew;
    public bool ShowForm => Sheet is not null || IsNew;
    public bool IsIdReadOnly => !IsNew;
    public bool ShowNoParts => HasSheet && Parts.Count == 0;
    public bool ShowNoFiles => HasSheet && Files.Count == 0;
    public bool CanEdit => IsNew || Allows(CutSheetActions.Edit);
    public bool CanAddPart => Allows(CutSheetActions.AddPart);
    public bool CanAddFile => Allows(CutSheetActions.AddFile);

    /// <summary>Not while the form has typed text: a new image changes the version that the form will save with.</summary>
    public bool CanSetImage => Allows(CutSheetActions.SetImage) && !IsDirty;

    public bool CanStartNew => !IsNew && !IsDirty;

    /// <summary>The form differs from the sheet it is based on.</summary>
    public bool IsDirty => IsNew || _base is { } sheet
        && (EditDescription != Text(sheet.Description) || EditNotes != Text(sheet.Notes) || MaterialKey(EditMaterial) != sheet.MaterialId);

    private bool Allows(string action) => HasSheet && Sheet!.AllowedActions.Contains(action);

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsConnected)) OnPropertyChanged(nameof(CanAct));
    }

    // Reading --------------------------------------------------------------------------------------------------------

    public override void OnServerChanged()
    {
        Sheets.Clear();
        Materials.Clear();
        Products.Clear();
        Lasers.Clear();
        IsNew = false;
        ClearSheet();
    }

    /// <summary>Reads the pickers, the list and the shown sheet again. The selection and the typed text stay.</summary>
    public override async Task RefreshAsync(ShopClient client)
    {
        await _refreshLock.WaitAsync();
        try
        {
            var choices = await client.CutSheetChoicesAsync();
            var rows = await client.CutSheetsAsync();
            if (client != Shell.Client) return;
            LoadChoices(choices);
            Sheets.Load(rows);
            if (Sheet is { } sheet && !IsNew) await LoadSheetAsync(client, sheet.Id);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or ServerRefusedException)
        {
            Show($"Cannot read the cut sheets: {e.Message}", refusal: true);
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private Task RefreshAsync() => Shell.Client is { } client ? RefreshAsync(client) : Task.CompletedTask;

    private void LoadChoices(CutSheetChoices choices)
    {
        var material = MaterialKey(EditMaterial);
        Replace(Materials, [new Choice("", "(none)"), .. choices.Materials]);
        Replace(Products, choices.Products);
        Replace(Lasers, choices.Lasers);
        EditMaterial = FindMaterial(material); // the same material in the new list
    }

    private static void Replace<T>(ObservableCollection<T> target, IReadOnlyList<T> values)
    {
        if (target.SequenceEqual(values)) return;
        target.Clear();
        foreach (var value in values) target.Add(value);
    }

    private void OnSheetSelectionChanged(CutSheetRow? row)
    {
        if (IsNew) return; // the person types a new sheet; the list does not take the form away
        if (row is null) ClearSheet();
        else if (row.Id != Sheet?.Id)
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
            var sheet = await client.CutSheetAsync(id);
            if (client != Shell.Client || Sheets.Selected?.Id != id || IsNew) return; // the person chose something else
            await ShowSheetAsync(client, sheet, takeTypedFields: true);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or ServerRefusedException)
        {
            Show($"Cannot read the cut sheet: {e.Message}", refusal: true);
        }
    }

    private async Task LoadSheetAsync(ShopClient client, long id)
    {
        var sheet = await client.CutSheetAsync(id);
        if (client == Shell.Client && Sheet?.Id == id && !IsNew) await ShowSheetAsync(client, sheet, takeTypedFields: !IsDirty);
    }

    /// <summary>
    /// Shows the sheet. A different sheet fills the form. For the same sheet, the form takes the new values only with
    /// takeTypedFields, and then only in the fields that the person did not change.
    /// </summary>
    private async Task ShowSheetAsync(ShopClient client, CutSheetDetail sheet, bool takeTypedFields)
    {
        var same = Sheet?.Id == sheet.Id && _base is not null;
        Sheet = sheet;
        if (!same) FillForm(sheet);
        else if (takeTypedFields)
        {
            var before = _base!;
            _base = sheet;
            if (EditDescription == Text(before.Description)) EditDescription = Text(sheet.Description);
            if (EditNotes == Text(before.Notes)) EditNotes = Text(sheet.Notes);
            if (MaterialKey(EditMaterial) == before.MaterialId) EditMaterial = FindMaterial(sheet.MaterialId);
        }
        NotifyForm();
        MergeRows(sheet);
        if (PartToRemove is { } part && !Parts.Contains(part)) PartToRemove = null;
        if (FileToRemove is { } file && !Files.Contains(file)) FileToRemove = null;
        await SheetImage.ShowAsync(client, sheet.ImageFileId);
    }

    private void FillForm(CutSheetDetail? sheet)
    {
        _base = sheet;
        EditCutSheetId = sheet?.CutSheetId ?? "";
        EditDescription = Text(sheet?.Description);
        EditNotes = Text(sheet?.Notes);
        EditMaterial = FindMaterial(sheet?.MaterialId);
        NotifyForm();
    }

    private void NotifyForm()
    {
        foreach (var name in new[] { nameof(IsDirty), nameof(CanSetImage), nameof(CanStartNew), nameof(CanEdit), nameof(CanAddPart), nameof(CanAddFile) })
            OnPropertyChanged(name);
    }

    /// <summary>The rows keep their objects, so a row with a typed quantity or file name keeps the text and the focus.</summary>
    private void MergeRows(CutSheetDetail sheet)
    {
        Merge(Parts, sheet.Parts, p => p.Id, p => new CutSheetPartRow(this, p), (row, p) => row.Update(p));
        Merge(Files, sheet.Files, f => f.Id, f => new ProgramFileRow(this, f), (row, f) => row.Update(f));
    }

    private static void Merge<TRow, TData>(ObservableCollection<TRow> rows, IReadOnlyList<TData> data, Func<TData, long> id,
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

    private void ClearSheet()
    {
        Sheet = null;
        FillForm(null);
        Parts.Clear();
        Files.Clear();
        PartToRemove = null;
        FileToRemove = null;
        SheetImage.Clear();
        Message = null;
        IsConflict = false;
    }

    // The sheet: new, save, undo, reload, image ----------------------------------------------------------------------

    [RelayCommand]
    private void StartNew()
    {
        if (IsNew) return;
        IsNew = true;
        ClearSheet();
        Sheets.Selected = null;
    }

    [RelayCommand]
    private void CancelNew()
    {
        if (!IsNew) return;
        IsNew = false;
        ClearSheet();
        Sheets.Refilter(); // the list selects a sheet again, and the form shows it
        if (Sheets.Selected is { } row && Sheet is null) _ = SelectAsync(row.Id);
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (Shell.Client is not { } client || IsWorking) return;
        if (IsNew)
        {
            await RunAsync(async () =>
            {
                var created = await client.CreateCutSheetAsync(new NewCutSheet(EditCutSheetId, EditDescription, MaterialKey(EditMaterial), EditNotes));
                IsNew = false;
                Sheet = null;
                await ShowSheetAsync(client, created, takeTypedFields: true);
                await RefreshAsync(client);
                Sheets.Selected = Sheets.Items.FirstOrDefault(r => r.Id == created.Id);
                return $"Cut sheet {created.CutSheetId} is saved.";
            });
            return;
        }
        if (Sheet is not { } sheet || _base is not { } form) return;
        await RunAsync(async () =>
        {
            var saved = await client.EditCutSheetAsync(sheet.Id, new CutSheetEdit(form.Version, EditDescription, MaterialKey(EditMaterial), EditNotes));
            FillForm(saved);
            await ShowSheetAsync(client, saved, takeTypedFields: true);
            return $"Cut sheet {saved.CutSheetId} is saved.";
        }, TypedText.Form);
    }

    /// <summary>Back to the values of the sheet that the form is based on.</summary>
    [RelayCommand]
    private void Undo()
    {
        FillForm(_base);
        IsConflict = false;
        Message = null;
    }

    /// <summary>After a conflict: the typed text goes, and the form shows the sheet as it is now.</summary>
    [RelayCommand]
    private async Task ReloadAsync()
    {
        IsConflict = false;
        Message = null;
        if (Shell.Client is not { } client || Sheet is not { } sheet) return;
        try
        {
            var now = await client.CutSheetAsync(sheet.Id);
            FillForm(now);
            await ShowSheetAsync(client, now, takeTypedFields: true);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or ServerRefusedException)
        {
            Show($"Cannot read the cut sheet: {e.Message}", refusal: true);
        }
    }

    /// <summary>Opens the file dialog, uploads the image and makes it the image of the sheet. The old image stays on the server.</summary>
    [RelayCommand]
    private async Task ChangeImageAsync()
    {
        if (Shell.Client is not { } client || Sheet is not { } sheet || _base is not { } form || ImagePicker is not { } picker || IsWorking) return;
        var image = await picker.PickAsync();
        if (image is null) return;
        await RunAsync(async () =>
        {
            var file = await client.UploadImageAsync(image.Name, image.Content);
            var saved = await client.SetCutSheetImageAsync(sheet.Id, new CutSheetImageEdit(form.Version, file.FileId));
            await ShowSheetAsync(client, saved, takeTypedFields: true);
            return $"The image {image.Name} is now the image of cut sheet {saved.CutSheetId}.";
        });
    }

    // Parts and program files ----------------------------------------------------------------------------------------

    [RelayCommand]
    private Task AddPartAsync() => OnSheetAsync(async (client, sheet) =>
    {
        var product = NewPartProduct?.Id;
        var result = await client.AddCutSheetPartAsync(sheet.Id, new NewCutSheetPart(product, Number(NewPartQuantity)));
        NewPartProduct = null;
        NewPartQuantity = "";
        return (result, $"Product {product} is on the sheet.");
    });

    internal Task SavePartAsync(CutSheetPartRow row) => OnSheetAsync(async (client, sheet) =>
        (await client.EditCutSheetPartAsync(sheet.Id, row.Id, new CutSheetPartEdit(row.Data.Version, Number(row.QuantityText))),
            $"The quantity of {row.Data.ProductId} is saved."), row.Accept, row.Rebase);

    internal void AskRemove(CutSheetPartRow row)
    {
        FileToRemove = null;
        PartToRemove = row;
        Message = null;
    }

    [RelayCommand]
    private Task RemovePartAsync() => PartToRemove is not { } row ? Task.CompletedTask : OnSheetAsync(async (client, sheet) =>
    {
        PartToRemove = null;
        return (await client.RemoveCutSheetPartAsync(sheet.Id, row.Id, row.Data.Version),
            $"{row.Data.ProductId} is no longer on the sheet. The program files stay.");
    });

    [RelayCommand]
    private Task AddFileAsync() => OnSheetAsync(async (client, sheet) =>
    {
        var laser = NewFileLaser;
        var result = await client.AddProgramFileAsync(sheet.Id, new NewProgramFile(laser, NewFileId));
        NewFileLaser = null;
        NewFileId = "";
        return (result, $"The program file for {laser} is saved.");
    });

    internal Task SaveFileAsync(ProgramFileRow row) => OnSheetAsync(async (client, sheet) =>
        (await client.EditProgramFileAsync(sheet.Id, row.Id, new ProgramFileEdit(row.Data.Version, row.FileIdText)),
            $"The program file for {row.Data.LaserId} is saved."), row.Accept, row.Rebase);

    internal void AskRemove(ProgramFileRow row)
    {
        PartToRemove = null;
        FileToRemove = row;
        Message = null;
    }

    [RelayCommand]
    private Task RemoveFileAsync() => FileToRemove is not { } row ? Task.CompletedTask : OnSheetAsync(async (client, sheet) =>
    {
        FileToRemove = null;
        return (await client.RemoveProgramFileAsync(sheet.Id, row.Id, row.Data.Version),
            $"The program file for {row.Data.LaserId} is removed.");
    });

    [RelayCommand]
    private Task ConfirmRemoveAsync() => PartToRemove is not null ? RemovePartAsync() : RemoveFileAsync();

    [RelayCommand]
    private void CancelRemove()
    {
        PartToRemove = null;
        FileToRemove = null;
    }

    /// <summary>The program file name that FileMaker used: the cut sheet id and the laser, for example "...-VENTIS1".</summary>
    partial void OnNewFileLaserChanged(string? value)
    {
        if (value is not null && Sheet is { } sheet && (NewFileId == "" || NewFileId.StartsWith(sheet.CutSheetId + "-", StringComparison.Ordinal)))
            NewFileId = $"{sheet.CutSheetId}-{value.Replace(" ", "").ToUpperInvariant()}";
    }

    /// <summary>A command on the shown sheet. The answer is the sheet after the command, or the sheet as it is now after a refusal.</summary>
    /// <param name="onSaved">The row whose text was saved takes the data of the server again.</param>
    /// <param name="onStale">The row whose text was refused as stale keeps the text, on the version that is now on the server.</param>
    private Task OnSheetAsync(Func<ShopClient, CutSheetDetail, Task<(CutSheetDetail Sheet, string Done)>> command, Action? onSaved = null,
        Action? onStale = null)
    {
        if (Shell.Client is not { } client || Sheet is not { } sheet || IsNew) return Task.CompletedTask;
        return RunAsync(async () =>
        {
            var (result, done) = await command(client, sheet);
            onSaved?.Invoke();
            await ShowSheetAsync(client, result, takeTypedFields: !IsDirty);
            return done;
        }, onStale is null ? TypedText.None : TypedText.Row, onStale);
    }

    private enum TypedText { None, Form, Row }

    /// <summary>Runs a command and shows its result. A refusal shows the reason, and the data as it is now; typed text stays.</summary>
    /// <param name="typedText">The text that the command sends: of the form, of a row, or none.</param>
    private async Task RunAsync(Func<Task<string>> command, TypedText typedText = TypedText.None, Action? onStale = null)
    {
        if (Shell.Client is not { } client || IsWorking) return;
        IsWorking = true;
        Message = null;
        IsConflict = false;
        try
        {
            Show(await command(), refusal: false);
        }
        catch (ServerRefusedException e)
        {
            Show(e.Message, refusal: true);
            // A different client saved first: the typed text stays, on the version that is now on the server, so
            // that a second Save keeps it. Reload (form) or Undo (row) shows the other change instead.
            var stale = e.Code == ErrorCodes.StaleVersion && typedText != TypedText.None;
            if (stale) onStale?.Invoke();
            if (e.CurrentAs<CutSheetDetail>() is { } current && current.Id == Sheet?.Id && !IsNew)
                await ShowSheetAsync(client, current, takeTypedFields: (stale && typedText == TypedText.Form) || !IsDirty);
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

    /// <summary>The screen as it was at the start: no filter, no quick find, the default order.</summary>
    [RelayCommand]
    private void Reset() => Sheets.Reset();

    private bool MatchesFilters(CutSheetRow row) =>
        row.CutSheetId.Contains(FilterCutSheetId.Trim(), StringComparison.CurrentCultureIgnoreCase)
        && (row.Description ?? "").Contains(FilterDescription.Trim(), StringComparison.CurrentCultureIgnoreCase)
        && (FilterProduct.Trim() == "" || row.ProductIds.Any(p => p.Contains(FilterProduct.Trim(), StringComparison.CurrentCultureIgnoreCase)));

    private void ClearFilterFields()
    {
        FilterCutSheetId = "";
        FilterDescription = "";
        FilterProduct = "";
    }

    partial void OnFilterCutSheetIdChanged(string value) => Sheets.Refilter();
    partial void OnFilterDescriptionChanged(string value) => Sheets.Refilter();
    partial void OnFilterProductChanged(string value) => Sheets.Refilter();

    // Helpers ----------------------------------------------------------------------------------------------------------

    private Choice? FindMaterial(string? id) => Materials.FirstOrDefault(m => m.Id == (id ?? ""));

    private static string? MaterialKey(Choice? material) => string.IsNullOrEmpty(material?.Id) ? null : material.Id;

    private static string Text(string? value) => value ?? "";

    /// <summary>A typed whole number, or null; the server says what is wrong with it.</summary>
    internal static int? Number(string text) =>
        int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var value) ? value : null;
}

/// <summary>A row of a list on the sheet, with its id.</summary>
public interface IRow
{
    long Id { get; }
}

/// <summary>A part on the sheet. The quantity can be typed; Save sends it with the version of the row.</summary>
public partial class CutSheetPartRow(CutSheetEntryPage page, CutSheetPart data) : ObservableObject, IRow
{
    public long Id => Data.Id;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsChanged), nameof(CanRemove))]
    public partial CutSheetPart Data { get; private set; } = data;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsChanged), nameof(CanRemove))]
    public partial string QuantityText { get; set; } = data.Quantity?.ToString() ?? "";

    public bool IsChanged => QuantityText.Trim() != (Data.Quantity?.ToString() ?? "");
    public bool CanEdit => Data.AllowedActions.Contains(CutSheetActions.Edit);
    public bool CanRemove => Data.AllowedActions.Contains(CutSheetActions.Remove) && !IsChanged;

    private bool _rebase;

    /// <summary>New data of the server. A typed quantity stays, with the version that it was typed on.</summary>
    internal void Update(CutSheetPart data)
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

    /// <summary>The quantity is saved: the row takes the next data of the server.</summary>
    internal void Accept() => Undo();

    /// <summary>The save was stale: the typed quantity stays, with the version of the next data.</summary>
    internal void Rebase() => _rebase = true;

    [RelayCommand] private Task SaveAsync() => page.SavePartAsync(this);
    [RelayCommand] private void Undo() => QuantityText = Data.Quantity?.ToString() ?? "";
    [RelayCommand] private void AskRemove() => page.AskRemove(this);
}

/// <summary>A laser program file of the sheet. The file name can be typed; a different laser is a new row.</summary>
public partial class ProgramFileRow(CutSheetEntryPage page, CutSheetProgramFile data) : ObservableObject, IRow
{
    public long Id => Data.Id;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsChanged), nameof(CanRemove), nameof(UsedText))]
    public partial CutSheetProgramFile Data { get; private set; } = data;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsChanged), nameof(CanRemove))]
    public partial string FileIdText { get; set; } = data.CutSheetFileId;

    public bool IsChanged => FileIdText.Trim() != Data.CutSheetFileId;
    public bool CanRemove => Data.AllowedActions.Contains(CutSheetActions.Remove) && !IsChanged;

    /// <summary>Why there is no Remove button: the jobs that use the file.</summary>
    public string? UsedText => Data.UsedByJobs.Count == 0 ? null
        : $"Job{(Data.UsedByJobs.Count == 1 ? "" : "s")} {string.Join(", ", Data.UsedByJobs)}";

    private bool _rebase;

    /// <summary>New data of the server. A typed name stays, with the version that it was typed on.</summary>
    internal void Update(CutSheetProgramFile data)
    {
        if (_rebase)
        {
            _rebase = false;
            var typed = FileIdText;
            Data = data;
            FileIdText = typed;
        }
        else if (!IsChanged)
        {
            Data = data;
            FileIdText = data.CutSheetFileId;
        }
    }

    internal void Accept() => Undo();

    internal void Rebase() => _rebase = true;

    [RelayCommand] private Task SaveAsync() => page.SaveFileAsync(this);
    [RelayCommand] private void Undo() => FileIdText = Data.CutSheetFileId;
    [RelayCommand] private void AskRemove() => page.AskRemove(this);
}
