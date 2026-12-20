using BadIdea.Client.Records;
using BadIdea.Client.Shared;
using BadIdea.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client.Pages;

/// <summary>
/// UI-10 Station Scheduling: one screen for Brake, Weld, Blast, Tap and Finishing, with the process as a parameter
/// (OD-06-02). The lines at the station (OP-STATION-01 for the process of the screen, BR-SCHED-04), the selected line
/// (Job Detail, Items on Order, the station details with its date, OP-SCHED-02), and the day panel of the process.
/// </summary>
public partial class StationSchedulingPage : Page
{
    private readonly SemaphoreSlim _refreshLock = new(1);
    private bool _loadedCompleted;
    private long? _selecting;

    public StationSchedulingPage(MainViewModel shell, string station) : base(shell, PageKeys.Scheduling(Stations.Key(station)))
    {
        Station = station;
        Scopes = new HashSet<string> { ChangeScopes.Queue(station), ChangeScopes.Schedule, ChangeScopes.Jobs };
        Queue = new(row => row.TaskId,
            new("Job ID", row => row.JobId),
            new("Product ID", row => row.ProductId),
            new("Description", row => row.Description),
            new("Priority", row => row.Priority),
            new("Task", row => row.Task),
            new($"{station} Status", row => row.TaskStatus),
            new("Job Status", row => row.JobStatusId),
            new($"{station} Date", row => row.ScheduleDate, row => Format.DateText(row.ScheduleDate)),
            new("Due", row => row.DueDate, row => Format.DateText(row.DueDate)))
        {
            NoRecordsText = $"No {station.ToLowerInvariant()} tasks.",
        };
        Queue.Filter = MatchesFilters;
        Queue.ClearingFilters += ClearFilterFields;
        Queue.SelectionChanged += row =>
        {
            if (row is not null && row.TaskId != TaskDetail?.TaskId) _ = SelectAsync(row.TaskId);
        };
        Header = new JobHeaderEditor(shell, StatusScreens.Queue);
        Header.Changed += RefreshAsync;
        Date = new TaskDateEditor(shell);
        Date.Changed += RefreshAsync;
        // UI-10: the product description, not the job description of layout 128 (product decision).
        Day = new DaySchedule(shell, $"{station} Schedule", hasResource: false, "Product ID", "Product", "Product Description", item => item.ProductId,
            (client, date, _) => client.StationDayAsync(station, date));
        Day.RowSelected += item => _ = SelectAsync(item.TaskId!.Value);
    }

    public string Station { get; }

    public override string Title => $"{Station} Schedule";
    public override IReadOnlySet<string> Scopes { get; }

    public JobHeaderEditor Header { get; }
    public TaskDateEditor Date { get; }
    public DaySchedule Day { get; }
    public StoredImage Image { get; } = new();

    public string DetailTitle => $"{Station} Details";
    public string DateLabel => $"{Station} Date";
    public string ProfileLabel => $"{Station} Profile";
    public string ItemsLabel => Station == Stations.Weld ? "Welds" : "Tooling";
    public string AverageLabel => $"Average {Station} Time";
    public string EstimateLabel => $"Est. {Station} Time";
    public bool HasProfile => Station is Stations.Brake or Stations.Blast;
    public bool HasItems => Station is Stations.Weld or Stations.Tap;
    public bool HasNotes => Station == Stations.Finishing;

    [ObservableProperty] public partial string FilterJobId { get; set; } = "";
    [ObservableProperty] public partial string FilterProduct { get; set; } = "";
    [ObservableProperty] public partial string? FilterStatus { get; set; }
    [ObservableProperty] public partial bool ShowCompleted { get; set; }

    public RecordList<StationQueueRow> Queue { get; }

    /// <summary>The task that the panels show.</summary>
    [ObservableProperty] public partial StationTask? TaskDetail { get; private set; }

    [ObservableProperty] public partial string? Message { get; private set; }

    public override void OnServerChanged()
    {
        Queue.Clear();
        TaskDetail = null;
        Header.OnServerChanged();
        Date.Show(null, keepTyped: false);
        Day.OnServerChanged();
        Image.Clear();
        Message = null;
    }

    /// <summary>Reads the list, the day and the shown task again. The selections stay.</summary>
    public override async Task RefreshAsync(ShopClient client)
    {
        await _refreshLock.WaitAsync();
        try
        {
            await Header.LoadChoicesAsync(client);
            var completed = ShowCompleted;
            var rows = await client.StationQueueAsync(Station, completed);
            if (client != Shell.Client) return;
            Queue.Load(rows, isNewList: completed != _loadedCompleted);
            _loadedCompleted = completed;
            await Day.RefreshAsync(client);
            if (TaskDetail is { } task) await LoadTaskAsync(client, task.TaskId, sameTask: true);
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

    /// <summary>Shows a line from the list or from the day list. The list on top selects it too, when it has it.</summary>
    private async Task SelectAsync(long taskId)
    {
        if (Shell.Client is not { } client) return;
        _selecting = taskId;
        try
        {
            await LoadTaskAsync(client, taskId, sameTask: false);
            if (Queue.Items.FirstOrDefault(r => r.TaskId == taskId) is { } row) Queue.Selected = row;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Message = $"Cannot read the task: {e.Message}";
        }
    }

    private async Task LoadTaskAsync(ShopClient client, long taskId, bool sameTask)
    {
        var task = await client.StationTaskAsync(taskId);
        var job = await client.JobAsync(task.JobId);
        if (client != Shell.Client || (sameTask ? TaskDetail?.TaskId : _selecting) != taskId) return;
        TaskDetail = task;
        Header.Show(job, keepTyped: sameTask);
        Date.Show(task, keepTyped: sameTask);
        var images = task.Panel?.Items.FirstOrDefault()?.Images ?? task.Panel?.Images ?? [];
        await Image.ShowAsync(client, images.Count == 0 ? null : images[0].FileId);
    }

    [RelayCommand]
    private void Reset()
    {
        ShowCompleted = false;
        Queue.Reset();
    }

    /// <summary>BR-SCHED-04: the filters search the lines of this process (the list is the queue of the station).</summary>
    private bool MatchesFilters(StationQueueRow row) =>
        row.JobId.ToString().Contains(FilterJobId.Trim())
        && row.ProductId.Contains(FilterProduct.Trim(), StringComparison.CurrentCultureIgnoreCase)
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
