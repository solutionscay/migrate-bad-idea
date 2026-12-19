using System.Collections.ObjectModel;
using BadIdea.Client.Records;
using BadIdea.Client.Shared;
using BadIdea.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client.Pages;

/// <summary>
/// UI-01 Master Job Queue, the first screen (BR-SYS-01): all active jobs, with the lines and tasks of the selected job.
/// A line selects the tasks and the part of Item Detail; "Show All" shows the tasks of all lines again. The status list
/// and "Cancel Job" change the job (OP-JOB-04, OP-JOB-05). A change in a different client shows without a click, and
/// the selected job and line stay.
/// </summary>
public partial class MasterJobQueuePage : Page
{
    private readonly SemaphoreSlim _refreshLock = new(1);
    private string? _loadedFilter;
    private bool _showingJob; // the line list changes because a job is shown, not because the person selected a line

    public MasterJobQueuePage(MainViewModel shell) : base(shell, PageKeys.MasterJobQueue)
    {
        Jobs.ClearingFilters += ClearFilterFields;
        Jobs.SelectionChanged += OnJobSelectionChanged;
        Status = new JobStatusEditor(shell, StatusScreens.Master);
        Status.Done += job => ShowJobAsync(job);
        Status.Message += Show;
        Status.Refused += RefreshAsync;
        Sheet = new Printing.JobSheetButton(shell, Show);
    }

    /// <summary>"Print job sheet" (UI-11, OP-SYS-01) of the selected job.</summary>
    public Printing.JobSheetButton Sheet { get; }

    public override string Title => "Master Job Queue";

    /// <summary>The job events: a laser command and a status change in any client name "jobs".</summary>
    public override IReadOnlySet<string> Scopes { get; } = new HashSet<string> { ChangeScopes.Jobs };

    // Filters and list. The server filters (OP-JOB-07); "Any status" shows all jobs.
    [ObservableProperty] public partial string FilterJobId { get; set; } = "";
    [ObservableProperty] public partial string FilterProduct { get; set; } = "";
    [ObservableProperty] public partial string? FilterStatus { get; set; }
    [ObservableProperty] public partial bool AnyStatus { get; set; }

    /// <summary>The columns of the FileMaker portal 327. Each header sorts by its own column (OD-06-07).</summary>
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
        NoRecordsText = "No jobs match.",
    };

    public JobStatusEditor Status { get; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsNotReleased), nameof(IsCanceled))]
    public partial MasterJobDetail? Job { get; private set; }

    /// <summary>The line that selects the tasks and Item Detail. Null: the tasks of all lines, and no part.</summary>
    [ObservableProperty] public partial MasterLine? SelectedLine { get; set; }

    public ObservableCollection<JobTask> Tasks { get; } = [];

    /// <summary>The part of the selected line (Item Detail).</summary>
    public StoredImage PartImage { get; } = new();

    [ObservableProperty] public partial string? Message { get; set; }
    [ObservableProperty] public partial bool IsMessageRefusal { get; set; }

    /// <summary>The job has no lines: Items on Order and Task Detail say "Not released yet."</summary>
    public bool IsNotReleased => Job is { Lines.Count: 0 };

    public bool IsCanceled => Job?.JobStatusId == JobStates.Canceled;

    public override void OnServerChanged()
    {
        Jobs.Clear();
        _loadedFilter = null;
        Status.OnServerChanged();
        ShowJob(null);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Reading
    // ---------------------------------------------------------------------------------------------------------------

    private string FilterKey => string.Join("|", FilterStatus, AnyStatus, FilterJobId.Trim(), FilterProduct.Trim());

    /// <summary>Reads the list and the selected job again. The selected job and line stay.</summary>
    public override async Task RefreshAsync(ShopClient client)
    {
        await _refreshLock.WaitAsync();
        try
        {
            if (Status.Choices.Count == 0) await Status.LoadChoicesAsync(client);
            string key;
            List<JobListRow> rows;
            do
            {
                key = FilterKey;
                rows = await client.MasterJobListAsync(FilterStatus, AnyStatus, FilterJobId, FilterProduct);
            } while (key != FilterKey && client == Shell.Client); // the person changed a filter meanwhile
            if (client != Shell.Client) return;
            Jobs.Load(rows, isNewList: key != _loadedFilter);
            _loadedFilter = key;
            if (Job is { } job)
            {
                var now = await client.MasterJobAsync(job.JobId);
                if (client == Shell.Client && Job?.JobId == now.JobId && now.Version >= Job.Version) await ShowJobAsync(now);
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            Show($"Cannot read the jobs: {e.Message}", true);
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private Task RefreshAsync() => Shell.Client is { } client ? RefreshAsync(client) : Task.CompletedTask;

    private void OnJobSelectionChanged(JobListRow? row)
    {
        if (row is null) ShowJob(null);
        else if (row.JobId != Job?.JobId)
        {
            Message = null;
            _ = SelectAsync(row.JobId);
        }
    }

    private async Task SelectAsync(int jobId)
    {
        if (Shell.Client is not { } client) return;
        try
        {
            var job = await client.MasterJobAsync(jobId);
            if (client != Shell.Client || Jobs.Selected?.JobId != jobId) return; // the person selected a different job
            await ShowJobAsync(job);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Show($"Cannot read job {jobId}: {e.Message}", true);
        }
    }

    /// <summary>Shows the job. For the same job, the selected line stays (if the job still has it); a different job has none (FileMaker script 34).</summary>
    private async Task ShowJobAsync(MasterJobDetail job)
    {
        ShowJob(job);
        if (Shell.Client is { } client && SelectedLine is { } line)
            await PartImage.ShowAsync(client, line.ProductImageFileId);
    }

    private void ShowJob(MasterJobDetail? job)
    {
        var line = job is not null && job.JobId == Job?.JobId ? SelectedLine?.ProductId : null;
        _showingJob = true;
        Job = job;
        SelectedLine = job?.Lines.FirstOrDefault(l => l.ProductId == line);
        _showingJob = false;
        ShowTasks();
        if (SelectedLine is null) PartImage.Clear();
        Status.Show(job?.JobId, job?.Version ?? 0, job?.JobStatusId, job?.AllowedActions ?? []);
        Sheet.JobId = job?.JobId;
    }

    private void ShowTasks()
    {
        Tasks.Clear();
        foreach (var task in Job?.Tasks.Where(t => SelectedLine is null || t.ProductId == SelectedLine.ProductId) ?? [])
            Tasks.Add(task);
    }

    partial void OnSelectedLineChanged(MasterLine? value)
    {
        if (_showingJob) return;
        ShowTasks();
        if (value is null) PartImage.Clear();
        else if (Shell.Client is { } client) _ = ShowImageAsync(client, value);
    }

    private async Task ShowImageAsync(ShopClient client, MasterLine line)
    {
        try
        {
            await PartImage.ShowAsync(client, line.ProductImageFileId);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Show($"Cannot read the image of {line.ProductId}: {e.Message}", true);
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Commands
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>"Show All": the tasks of all lines (FileMaker button 286).</summary>
    [RelayCommand]
    private void ShowAllLines() => SelectedLine = null;

    /// <summary>The list as at the start: In Queue, Pending and In Progress, no filter, no quick find, the default order.</summary>
    [RelayCommand]
    private void Reset()
    {
        AnyStatus = false;
        Jobs.Reset();
    }

    private void Show(string text, bool refusal)
    {
        IsMessageRefusal = refusal;
        Message = text;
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
}
