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
/// UI-02 Job Entry: the list of jobs, New Job, the fields of the selected job, and "Move To Job Queue" (the release).
/// A field saves itself as in FileMaker: a list when a value is selected, a text box when the person leaves it or
/// presses Enter. Each save sends the version that the page read. The server applies the rules (BR-JOB-02, BR-JOB-04)
/// and the page shows its answer. Text that the person typed and did not save yet stays, also after a refusal and
/// after a change from a different client.
/// </summary>
public partial class JobEntryPage : Page
{
    /// <summary>The fields that the person can change, as text for a dirty check. The order is the order of the screen.</summary>
    private static readonly string[] FieldNames =
        [nameof(Customer), nameof(Description), nameof(ShippingId), nameof(Priority), nameof(DueDate), nameof(SelectedProduct),
         nameof(Quantity), nameof(SelectedCutSheet), nameof(LaserId)];

    private readonly SemaphoreSlim _refreshLock = new(1);
    private readonly SemaphoreSlim _saveLock = new(1);
    private string? _loadedFilter;
    private bool _showingJob; // the fields change because a job is shown, not because the person changed them

    public JobEntryPage(MainViewModel shell) : base(shell, PageKeys.JobEntry)
    {
        Jobs.ClearingFilters += ClearFilterFields;
        Jobs.SelectionChanged += OnJobSelectionChanged;
        shell.PropertyChanged += OnShellChanged;
        // The status list of Job Entry (BR-JOB-10) and Cancel Job, with OP-JOB-04 and OP-JOB-05.
        Status = new JobStatusEditor(shell, StatusScreens.Entry);
        Status.Done += _ => RefreshAsync();
        Status.Message += Show;
        Status.Refused += RefreshAsync;
    }

    public JobStatusEditor Status { get; }

    public override string Title => "Job Entry";
    public override IReadOnlySet<string> Scopes { get; } = new HashSet<string> { ChangeScopes.Jobs };

    /// <summary>The view moves the focus: "customer" after New Job, "cut-sheet" after a product with several sheets.</summary>
    public event Action<string>? FocusRequested;

    // Filters and list. The server filters (OP-JOB-07); "Any status" shows all jobs (OD-06-13).
    [ObservableProperty] public partial string FilterJobId { get; set; } = "";
    [ObservableProperty] public partial string FilterProduct { get; set; } = "";
    [ObservableProperty] public partial string? FilterStatus { get; set; }
    [ObservableProperty] public partial bool AnyStatus { get; set; }

    public RecordList<JobListRow> Jobs { get; } = new(row => row.JobId,
        new("Job ID", row => row.JobId),
        new("Job Description", row => row.Description),
        new("Product", row => row.ProductId),
        new("Priority", row => row.Priority),
        new("Min Task", row => row.MinTask),
        new("Status", row => row.TaskStatus),
        new("Job Status", row => row.JobStatusId),
        new("Customer", row => row.Customer),
        new("Start Date", row => row.StartDate, row => Format.DateText(row.StartDate)),
        new("Due", row => row.DueDate, row => Format.DateText(row.DueDate)))
    {
        NoRecordsText = "No jobs match.", // the server filters, so an empty list is always the result of the filters
    };

    // Lists of the fields
    public ObservableCollection<ProductChoice> Products { get; } = [];
    public ObservableCollection<string> Shipping { get; } = [];
    public ObservableCollection<int> Priorities { get; } = [];

    // The selected job as the server sent it
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit), nameof(CanChangePart), nameof(CanRelease), nameof(ReleaseNote), nameof(ReleaseQuestion), nameof(IsNotReleased))]
    public partial JobEntryDetail? Job { get; set; }

    public StoredImage ProductImage { get; } = new();
    public StoredImage CutSheetImage { get; } = new();

    // The fields that the person changes
    [ObservableProperty] public partial string Customer { get; set; } = "";
    [ObservableProperty] public partial string Description { get; set; } = "";
    [ObservableProperty] public partial string? ShippingId { get; set; }
    [ObservableProperty] public partial int? Priority { get; set; }
    [ObservableProperty] public partial string DueDate { get; set; } = "";
    [ObservableProperty] public partial ProductChoice? SelectedProduct { get; set; }
    [ObservableProperty] public partial string Quantity { get; set; } = "";
    [ObservableProperty] public partial CutSheetChoice? SelectedCutSheet { get; set; }
    [ObservableProperty] public partial string? LaserId { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanAct), nameof(CanEdit), nameof(CanChangePart))]
    public partial bool IsWorking { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanRelease))]
    public partial bool IsConfirmingRelease { get; set; }

    // Result of the last command
    [ObservableProperty] public partial string? Message { get; set; }
    [ObservableProperty] public partial bool IsMessageRefusal { get; set; }

    public bool CanAct => Shell.IsConnected && !IsWorking;
    public bool CanEdit => Allows(JobActions.Update) && CanAct;
    public bool CanChangePart => Allows(JobActions.ChangePart) && CanAct;

    /// <summary>The button shows only when the server permits the release (allowed_actions).</summary>
    public bool CanRelease => Allows(JobActions.Release) && !IsConfirmingRelease;

    /// <summary>The job has no lines yet: the Job Queue panel says so.</summary>
    public bool IsNotReleased => Job is { Lines.Count: 0 };

    /// <summary>Why the job cannot go to the job queue yet.</summary>
    public string? ReleaseNote => Job?.ReleaseNote;

    /// <summary>The release cannot be undone, so the page asks first.</summary>
    public string ReleaseQuestion => Job is { } job
        ? $"Move job {job.JobId} to the job queue? This makes {Lines(job.PartsOnSheet.Count)} and their tasks. It cannot be undone."
        : "";

    private bool Allows(string action) => Job?.AllowedActions.Contains(action) == true;

    private static string Lines(int count) => count == 1 ? "1 job line" : $"{count} job lines";

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.IsConnected)) return;
        OnPropertyChanged(nameof(CanAct));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanChangePart));
    }

    public override void OnServerChanged()
    {
        Jobs.Clear();
        _loadedFilter = null;
        Products.Clear();
        Shipping.Clear();
        Priorities.Clear();
        Status.OnServerChanged();
        ClearJob();
    }

    private void ClearJob()
    {
        IsConfirmingRelease = false;
        ShowFields(null, keepTyped: false);
        Job = null;
        ProductImage.Clear();
        CutSheetImage.Clear();
        Message = null;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Reading
    // ---------------------------------------------------------------------------------------------------------------

    private string FilterKey => string.Join("|", FilterStatus, AnyStatus, FilterJobId.Trim(), FilterProduct.Trim());

    /// <summary>Reads the list and the selected job again. The selection and the typed text stay.</summary>
    public override async Task RefreshAsync(ShopClient client)
    {
        await _refreshLock.WaitAsync();
        try
        {
            if (Products.Count == 0) await LoadChoicesAsync(client);
            if (Status.Choices.Count == 0) await Status.LoadChoicesAsync(client);
            string key;
            List<JobListRow> rows;
            do
            {
                key = FilterKey;
                rows = await client.JobListAsync(FilterStatus, AnyStatus, FilterJobId, FilterProduct);
            } while (key != FilterKey && client == Shell.Client); // the person changed a filter meanwhile
            if (client != Shell.Client) return;
            Jobs.Load(rows, isNewList: key != _loadedFilter);
            _loadedFilter = key;
            if (Job is { } job) await LoadJobAsync(client, job.JobId);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            Show($"Cannot read the jobs: {e.Message}", refusal: true);
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private Task RefreshAsync() => Shell.Client is { } client ? RefreshAsync(client) : Task.CompletedTask;

    private async Task LoadChoicesAsync(ShopClient client)
    {
        var choices = await client.JobEntryChoicesAsync();
        if (client != Shell.Client) return;
        _showingJob = true; // filling the lists can make a list control clear its selection
        Products.Clear();
        foreach (var product in choices.Products) Products.Add(product);
        Shipping.Clear();
        foreach (var shipping in choices.Shipping) Shipping.Add(shipping);
        Priorities.Clear();
        foreach (var priority in choices.Priorities) Priorities.Add(priority);
        _showingJob = false;
    }

    private void OnJobSelectionChanged(JobListRow? row)
    {
        if (row is null) ClearJob();
        else if (row.JobId != Job?.JobId)
        {
            Message = null;
            IsConfirmingRelease = false;
            _ = SelectAsync(row.JobId);
        }
    }

    private async Task SelectAsync(int jobId)
    {
        if (Shell.Client is not { } client) return;
        try
        {
            var job = await client.JobEntryAsync(jobId);
            if (client != Shell.Client || Jobs.Selected?.JobId != jobId) return; // the person selected a different job
            await ShowJobAsync(client, job, keepTyped: false);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Show($"Cannot read job {jobId}: {e.Message}", refusal: true);
        }
    }

    private async Task LoadJobAsync(ShopClient client, int jobId)
    {
        var job = await client.JobEntryAsync(jobId);
        if (client == Shell.Client && Job?.JobId == jobId && job.Version >= Job.Version) await ShowJobAsync(client, job, keepTyped: true);
    }

    private async Task ShowJobAsync(ShopClient client, JobEntryDetail job, bool keepTyped)
    {
        if (job.JobId != Job?.JobId || job.Version != Job.Version) IsConfirmingRelease = false;
        ShowFields(job, keepTyped);
        await ProductImage.ShowAsync(client, job.ProductImageFileId);
        await CutSheetImage.ShowAsync(client, job.CutSheetImageFileId);
    }

    /// <summary>
    /// Shows the job in the fields. With keepTyped, a field that the person changed and did not save yet keeps the
    /// typed value; the other fields show the new values.
    /// </summary>
    private void ShowFields(JobEntryDetail? job, bool keepTyped)
    {
        var typed = keepTyped && Job is { } shown && job?.JobId == shown.JobId ? ChangedFields(shown) : [];
        _showingJob = true;
        Job = job;
        if (!typed.Contains(nameof(Customer))) Customer = job?.Customer ?? "";
        if (!typed.Contains(nameof(Description))) Description = job?.Description ?? "";
        if (!typed.Contains(nameof(ShippingId))) ShippingId = job?.ShippingId;
        if (!typed.Contains(nameof(Priority))) Priority = job?.Priority;
        if (!typed.Contains(nameof(DueDate))) DueDate = Format.DateText(job?.DueDate);
        if (!typed.Contains(nameof(SelectedProduct)))
            SelectedProduct = job?.ProductId is { } product ? Products.FirstOrDefault(p => p.ProductId == product) ?? new(product, job.ProductDescription) : null;
        if (!typed.Contains(nameof(Quantity))) Quantity = job?.QuantityOrdered?.ToString(CultureInfo.CurrentCulture) ?? "";
        if (!typed.Contains(nameof(SelectedCutSheet)))
            SelectedCutSheet = job?.CutSheetChoices.FirstOrDefault(c => c.CutSheetId == job.CutSheetId)
                ?? (job?.CutSheetId is { } sheet ? new CutSheetChoice(sheet, job.CutSheetDescription) : null);
        if (!typed.Contains(nameof(LaserId))) LaserId = job?.LaserId;
        _showingJob = false;
        Status.Show(job?.JobId, job?.Version ?? 0, job?.JobStatusId, job?.AllowedActions ?? []);
    }

    /// <summary>The fields whose value is not the value of the job.</summary>
    private HashSet<string> ChangedFields(JobEntryDetail job)
    {
        var saved = FieldsOf(job);
        var shown = FieldTexts();
        return FieldNames.Where((_, i) => saved[i] != shown[i]).ToHashSet();
    }

    private static string?[] FieldsOf(JobEntryDetail job) =>
        [job.Customer ?? "", job.Description ?? "", job.ShippingId, job.Priority?.ToString(CultureInfo.InvariantCulture),
         Format.DateText(job.DueDate), job.ProductId, job.QuantityOrdered?.ToString(CultureInfo.CurrentCulture) ?? "", job.CutSheetId, job.LaserId];

    private string?[] FieldTexts() =>
        [Customer.Trim(), Description.Trim(), ShippingId, Priority?.ToString(CultureInfo.InvariantCulture),
         DueDate.Trim(), SelectedProduct?.ProductId, Quantity.Trim(),
         SelectedCutSheet?.CutSheetId, LaserId];

    // ---------------------------------------------------------------------------------------------------------------
    // Commands
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>OP-JOB-01: a new job with the next number. The list shows it, and the focus goes to Customer.</summary>
    [RelayCommand]
    private async Task NewJobAsync()
    {
        if (Shell.Client is not { } client || IsWorking) return;
        IsWorking = true;
        Message = null;
        try
        {
            var job = await client.CreateJobAsync(new JobFields());
            // The new job must show in the list: the filters go, as after Reset.
            Jobs.Reset();
            AnyStatus = false;
            await RefreshAsync();
            if (Jobs.Items.FirstOrDefault(r => r.JobId == job.JobId) is { } row) Jobs.Selected = row;
            await ShowJobAsync(client, job, keepTyped: false);
            Show($"Job {job.JobId} is new.", refusal: false);
            FocusRequested?.Invoke("customer");
        }
        catch (JobRefusedException e)
        {
            Show(e.Message, refusal: true);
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

    /// <summary>
    /// OP-JOB-02: saves the changed fields with the version that the page read. Nothing happens when no field changed.
    /// The view calls it when a text box loses the focus or gets Enter; a list calls it when its value changes.
    /// </summary>
    [RelayCommand]
    public async Task SaveAsync()
    {
        await _saveLock.WaitAsync();
        try
        {
            if (Shell.Client is not { } client || Job is not { } job || ChangedFields(job).Count == 0) return;
            int? quantity = null;
            if (Quantity.Trim() != "")
            {
                if (!int.TryParse(Quantity.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var number))
                {
                    Show("The order quantity must be a whole number.", refusal: true);
                    return;
                }
                quantity = number;
            }
            DateOnly? dueDate = null;
            if (DueDate.Trim() != "")
            {
                if (!DateOnly.TryParse(DueDate.Trim(), CultureInfo.CurrentCulture, out var date))
                {
                    Show($"The due date must be a date, for example {Format.DateText(DateOnly.FromDateTime(DateTime.Today.AddDays(14)))}.", refusal: true);
                    return;
                }
                dueDate = date;
            }
            var productChanged = SelectedProduct?.ProductId != job.ProductId;
            IsWorking = true;
            try
            {
                var saved = await client.UpdateJobAsync(job.JobId, new JobFields
                {
                    Version = job.Version, Customer = Customer, Description = Description, ShippingId = ShippingId, Priority = Priority,
                    DueDate = dueDate, ProductId = SelectedProduct?.ProductId,
                    QuantityOrdered = quantity, CutSheetId = SelectedCutSheet?.CutSheetId, LaserId = LaserId,
                });
                Message = null;
                if (Job?.JobId == saved.JobId) await ShowJobAsync(client, saved, keepTyped: false);
                // BR-JOB-02: with several sheets for the new product, the person selects one next.
                if (productChanged && saved.CutSheetId is null && saved.CutSheetChoices.Count > 1) FocusRequested?.Invoke("cut-sheet");
            }
            catch (JobRefusedException e)
            {
                Show(e.Message, refusal: true);
                // The page shows the job as it is now; the values that the person typed stay in their fields.
                if (e.Current is { } current && Job?.JobId == current.JobId) await ShowJobAsync(client, current, keepTyped: true);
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
        finally
        {
            _saveLock.Release();
        }
        await RefreshAsync();
    }

    [RelayCommand]
    private void AskRelease()
    {
        Message = null; // the question takes its place
        IsConfirmingRelease = true;
    }

    [RelayCommand] private void CancelRelease() => IsConfirmingRelease = false;

    /// <summary>OP-JOB-03, after the person said yes.</summary>
    [RelayCommand]
    private async Task ReleaseAsync()
    {
        if (Shell.Client is not { } client || Job is not { } job || IsWorking) return;
        IsConfirmingRelease = false;
        IsWorking = true;
        Message = null;
        try
        {
            var released = await client.ReleaseJobAsync(job.JobId, job.Version);
            Show($"Job {job.JobId} is in the job queue with {Lines(released.Lines.Count)}.", refusal: false);
            if (Job?.JobId == job.JobId) await ShowJobAsync(client, released, keepTyped: true);
        }
        catch (JobRefusedException e)
        {
            Show(e.Message, refusal: true);
            if (e.Current is { } current && Job?.JobId == current.JobId) await ShowJobAsync(client, current, keepTyped: true);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Show($"No answer from the server: {e.Message}", refusal: true);
        }
        finally
        {
            IsWorking = false;
        }
        await RefreshAsync();
    }

    private void Show(string text, bool refusal)
    {
        IsMessageRefusal = refusal;
        Message = text;
    }

    /// <summary>The list as at the start: Entry and In Queue, no filter, no quick find, the default order.</summary>
    [RelayCommand]
    private void Reset()
    {
        AnyStatus = false;
        Jobs.Reset();
    }

    private void ClearFilterFields()
    {
        FilterJobId = "";
        FilterProduct = "";
        FilterStatus = null;
    }

    partial void OnFilterJobIdChanged(string value) => _ = RefreshAsync();
    partial void OnFilterProductChanged(string value) => _ = RefreshAsync();
    partial void OnFilterStatusChanged(string? value) => _ = RefreshAsync();
    partial void OnAnyStatusChanged(bool value) => _ = RefreshAsync();

    // A list saves when its value changes. A text box saves when the view calls SaveAsync.
    partial void OnShippingIdChanged(string? value) => SaveSelection();
    partial void OnPriorityChanged(int? value) => SaveSelection();
    partial void OnSelectedProductChanged(ProductChoice? value) => SaveSelection();
    partial void OnSelectedCutSheetChanged(CutSheetChoice? value) => SaveSelection();
    partial void OnLaserIdChanged(string? value) => SaveSelection();

    private void SaveSelection()
    {
        if (!_showingJob) _ = SaveAsync();
    }
}
