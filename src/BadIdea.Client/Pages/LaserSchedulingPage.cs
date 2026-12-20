using BadIdea.Client.Records;
using BadIdea.Client.Shared;
using BadIdea.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client.Pages;

/// <summary>
/// UI-09 Laser Scheduling: the laser jobs, the job that the person selects (Job Detail, Items on Order, Laser Details
/// with its laser and laser date, OP-SCHED-01), and the day panel of a laser (OP-SCHED-03). A job is selected in the
/// list on top or in the day list.
/// </summary>
public partial class LaserSchedulingPage : Page
{
    private readonly SemaphoreSlim _refreshLock = new(1);
    private bool _loadedCompleted;

    public LaserSchedulingPage(MainViewModel shell) : base(shell, PageKeys.LaserScheduling)
    {
        Queue.Filter = MatchesFilters;
        Queue.ClearingFilters += ClearFilterFields;
        Queue.SelectionChanged += row =>
        {
            if (row is not null && row.JobId != Job?.JobId) _ = SelectAsync(row.JobId);
        };
        Header = new JobHeaderEditor(shell, StatusScreens.Queue);
        Header.Changed += RefreshAsync;
        Schedule = new LaserScheduleEditor(shell);
        Schedule.Changed += RefreshAsync;
        Day = new DaySchedule(shell, "Laser Schedule", hasResource: true, "Laser Status", "Status", "Description", item => item.Status,
            (client, date, laser) => client.LaserDayAsync(date, laser!));
        Day.RowSelected += item => _ = SelectAsync(item.JobId);
    }

    public override string Title => "Laser Schedule";

    /// <summary>The laser queue shows the laser and the date; the schedule event comes with each schedule edit.</summary>
    public override IReadOnlySet<string> Scopes { get; } = new HashSet<string> { ChangeScopes.Laser, ChangeScopes.Schedule, ChangeScopes.Jobs };

    public JobHeaderEditor Header { get; }
    public LaserScheduleEditor Schedule { get; }
    public DaySchedule Day { get; }
    public StoredImage CutSheetImage { get; } = new();

    [ObservableProperty] public partial string FilterJobId { get; set; } = "";
    [ObservableProperty] public partial string FilterProduct { get; set; } = "";
    [ObservableProperty] public partial string? FilterStatus { get; set; }
    [ObservableProperty] public partial bool ShowCompleted { get; set; }

    public RecordList<LaserQueueRow> Queue { get; } = new(row => row.JobId,
        new("Job ID", row => row.JobId),
        new("Product ID", row => row.ProductId),
        new("Description", row => row.Description),
        new("Priority", row => row.Priority),
        new("Task", row => row.Task),
        new("Laser Status", row => row.LaserStatus),
        new("Job Status", row => row.JobStatusId),
        new("Laser", row => row.LaserId),
        new("Laser Date", row => row.LaserScheduleDate, row => Format.DateText(row.LaserScheduleDate)),
        new("Due", row => row.DueDate, row => Format.DateText(row.DueDate)))
    {
        NoRecordsText = "No laser jobs.",
    };

    /// <summary>The job that the panels show.</summary>
    [ObservableProperty] public partial JobDetail? Job { get; private set; }

    [ObservableProperty] public partial string? Message { get; private set; }

    public override void OnServerChanged()
    {
        Queue.Clear();
        Job = null;
        Header.OnServerChanged();
        Schedule.OnServerChanged();
        Day.OnServerChanged();
        CutSheetImage.Clear();
        Message = null;
    }

    /// <summary>Reads the list, the day and the shown job again. The selections stay.</summary>
    public override async Task RefreshAsync(ShopClient client)
    {
        await _refreshLock.WaitAsync();
        try
        {
            await Header.LoadChoicesAsync(client);
            await Day.LoadResourcesAsync(client);
            var completed = ShowCompleted;
            var rows = await client.LaserQueueAsync(completed);
            if (client != Shell.Client) return;
            Queue.Load(rows, isNewList: completed != _loadedCompleted);
            _loadedCompleted = completed;
            await Day.RefreshAsync(client);
            if (Job is { } job) await LoadJobAsync(client, job.JobId);
            Message = null;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Message = $"Cannot read the schedule: {e.Message}";
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private Task RefreshAsync() => Shell.Client is { } client ? RefreshAsync(client) : Task.CompletedTask;

    private int? _selecting;

    /// <summary>Shows a job from the list or from the day list. The list on top selects it too, when it has it.</summary>
    private async Task SelectAsync(int jobId)
    {
        if (Shell.Client is not { } client) return;
        _selecting = jobId;
        try
        {
            var job = await client.JobAsync(jobId);
            if (client != Shell.Client || _selecting != jobId) return; // the person selected a different job
            await ShowJobAsync(client, job, sameJob: false);
            if (Queue.Items.FirstOrDefault(r => r.JobId == jobId) is { } row) Queue.Selected = row;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Message = $"Cannot read job {jobId}: {e.Message}";
        }
    }

    private async Task LoadJobAsync(ShopClient client, int jobId)
    {
        var job = await client.JobAsync(jobId);
        if (client == Shell.Client && Job?.JobId == jobId) await ShowJobAsync(client, job, sameJob: true);
    }

    private async Task ShowJobAsync(ShopClient client, JobDetail job, bool sameJob)
    {
        Job = job;
        Header.Show(job, keepTyped: sameJob);
        await Schedule.ShowAsync(client, job, keepTyped: sameJob);
        await CutSheetImage.ShowAsync(client, job.CutSheetImageFileId);
    }

    [RelayCommand]
    private void Reset()
    {
        ShowCompleted = false;
        Queue.Reset();
    }

    private bool MatchesFilters(LaserQueueRow row) =>
        row.JobId.ToString().Contains(FilterJobId.Trim())
        && (row.ProductId ?? "").Contains(FilterProduct.Trim(), StringComparison.CurrentCultureIgnoreCase)
        && (FilterStatus is null || row.JobStatusId == FilterStatus);

    private void ClearFilterFields()
    {
        FilterJobId = "";
        FilterProduct = "";
        FilterStatus = null;
    }

    partial void OnFilterJobIdChanged(string value) => Queue.Refilter();
    partial void OnFilterProductChanged(string value) => Queue.Refilter();
    partial void OnFilterStatusChanged(string? value) => Queue.Refilter();
    partial void OnShowCompletedChanged(bool value) => _ = RefreshAsync();
}
