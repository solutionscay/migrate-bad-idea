using System.ComponentModel;
using BadIdea.Client.Records;
using BadIdea.Client.Shared;
using BadIdea.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client.Pages;

/// <summary>
/// UI-08 Station Queue: one screen for Brake, Weld, Blast, Tap and Finishing, with the station as a parameter
/// (OD-06-01, D-07). The lines whose open task is at the station, and the commands start, pause, resume and complete.
/// It uses the parts of the Laser Queue: the record toolbar, the filter block, Job Detail with its header edits
/// (screen "queue") and the Time Worked list.
/// </summary>
public partial class StationQueuePage : Page
{
    private readonly SemaphoreSlim _refreshLock = new(1);
    private bool _loadedCompleted;

    public StationQueuePage(MainViewModel shell, string station) : base(shell, PageKeys.Queue(Stations.Key(station)))
    {
        Station = station;
        Scopes = new HashSet<string> { ChangeScopes.Queue(station), ChangeScopes.Jobs };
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
            NoRecordsText = $"No {station.ToLowerInvariant()} tasks ready.",
        };
        Queue.Filter = MatchesFilters;
        Queue.ClearingFilters += ClearFilterFields;
        Queue.SelectionChanged += OnQueueSelectionChanged;
        shell.PropertyChanged += OnShellChanged;
        Header = new JobHeaderEditor(shell, StatusScreens.Queue);
        Header.Changed += RefreshAsync;
        Times = new TimeEditor(shell, hasQuantity: true, (client, id, edit) => client.EditTaskTimeAsync(id, edit));
        Times.Changed += RefreshAsync;
        PrintQuestion = new Printing.SheetQuestion(shell, Show);
        Date = new TaskDateEditor(shell);
        Date.Changed += RefreshAsync;
        // One message line at a time: a message of the date editor takes the place of the message of a command (see Show).
        Date.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(TaskDateEditor.Message) && Date.Message is not null) Message = null; };
    }

    /// <summary>The station date of the task (OP-SCHED-02, #11), while the server permits the edit.</summary>
    public TaskDateEditor Date { get; }

    /// <summary>The Time Worked list of the task and "Edit Time Worked" (OP-TIME-01, #10). Always permitted at a station.</summary>
    public TimeEditor Times { get; }

    /// <summary>The process of this screen: Brake, Weld, Blast, Tap or Finishing.</summary>
    public string Station { get; }

    public override string Title => $"{Station} Queue";
    public override IReadOnlySet<string> Scopes { get; }

    /// <summary>The Job Detail panel: the job of the selected line and the edits of its header.</summary>
    public JobHeaderEditor Header { get; }

    /// <summary>The question "Print the job sheet?" after a Complete of this screen (BR-SYS-02, D-13).</summary>
    public Printing.SheetQuestion PrintQuestion { get; }

    // The labels that name the station (UI-08: the date label shows the process of the screen, not "Brake Date").
    public string DetailTitle => $"{Station} Detail";
    public string StatusLabel => $"{Station} Status";
    public string DateLabel => $"{Station} Date";
    public string ImageTitle => $"{Station} Image";
    public string ProfileLabel => $"{Station} Profile";
    public string ItemsLabel => Station == Stations.Weld ? "Welds" : "Tooling";

    // The station panel of each process
    public bool HasProfile => Station is Stations.Brake or Stations.Blast;
    public bool HasItems => Station is Stations.Weld or Stations.Tap;
    public bool HasNotes => Station == Stations.Finishing;
    public bool HasSpecs => Station == Stations.Weld;
    public bool HasImages => Station != Stations.Blast;

    // Filters and list
    [ObservableProperty] public partial string FilterJobId { get; set; } = "";
    [ObservableProperty] public partial string FilterProduct { get; set; } = "";
    [ObservableProperty] public partial string? FilterStatus { get; set; }
    [ObservableProperty] public partial bool ShowCompleted { get; set; }

    public RecordList<StationQueueRow> Queue { get; }

    // Selected line
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart), nameof(CanResume), nameof(CanPause), nameof(CanComplete), nameof(LineNote),
        nameof(IsTaskComplete), nameof(CompleteQuestion))]
    public partial StationTask? TaskDetail { get; set; }

    /// <summary>A weld profile or a tap tooling of the part; its images and specifications show.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Specs))] public partial StationItem? SelectedItem { get; set; }

    public IReadOnlyList<StationWeldSpec> Specs => SelectedItem?.Specs ?? [];

    // The image of the station panel: one image at a time, with the buttons for the others.
    public StoredImage Image { get; } = new();
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ImageCaption), nameof(HasMoreImages))]
    public partial IReadOnlyList<StationImage> Images { get; private set; } = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ImageCaption))] public partial int ImageIndex { get; private set; }
    public bool HasMoreImages => Images.Count > 1;
    public string? ImageCaption => Images.Count == 0 ? null
        : string.Join(": ", new[] { $"{ImageIndex + 1} of {Images.Count}", Images[ImageIndex].Caption }.Where(t => !string.IsNullOrEmpty(t)));

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanAct))] public partial bool IsWorking { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanPause), nameof(CanComplete))]
    public partial bool IsConfirmingComplete { get; set; }

    // Result of the last command
    [ObservableProperty] public partial string? Message { get; set; }
    [ObservableProperty] public partial bool IsMessageRefusal { get; set; }

    public bool CanAct => Shell.IsConnected && !IsWorking;
    public bool CanStart => Offers(TaskActions.Start);
    public bool CanResume => Offers(TaskActions.Resume);
    public bool CanPause => Offers(TaskActions.Pause) && !IsConfirmingComplete;
    public bool CanComplete => Offers(TaskActions.Complete) && !IsConfirmingComplete;
    public bool IsTaskComplete => TaskDetail?.TaskStatus == TaskStates.Completed;

    /// <summary>UI-08: a line that is at a different station, or complete, has no action button; this says why.</summary>
    public string? LineNote => TaskDetail switch
    {
        null => null,
        { LineAt: null } => "The line is complete.",
        { LineAt: var at } when at != TaskDetail.ProcessId => $"Line is at {at}.",
        _ => null,
    };

    /// <summary>The question before a complete gives the process and the part (UI-08).</summary>
    public string? CompleteQuestion => TaskDetail is { } task ? $"Complete {task.ProcessId} for {task.ProductId}? The next step becomes ready." : null;

    /// <summary>A button shows only when the server permits the action (allowed_actions).</summary>
    private bool Offers(string action) => TaskDetail?.AllowedActions.Contains(action) == true;

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsConnected)) OnPropertyChanged(nameof(CanAct));
    }

    public override void OnServerChanged()
    {
        Queue.Clear();
        ClearTask(keepMessage: false);
        Header.OnServerChanged();
        PrintQuestion.Offer = null;
    }

    /// <param name="keepMessage">True when the line left the list (for example a complete): its message stays.</param>
    private void ClearTask(bool keepMessage)
    {
        TaskDetail = null;
        Header.Show(null, keepTyped: false);
        Times.Clear();
        Date.Show(null, keepTyped: false);
        ShowPanel(null);
        if (!keepMessage) Message = null;
    }

    /// <summary>Reads the list and the selected line again. The selection stays.</summary>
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
            if (TaskDetail is { } task) await LoadTaskAsync(client, task.TaskId);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Show($"Cannot read the queue: {e.Message}", refusal: true);
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private Task RefreshAsync() => Shell.Client is { } client ? RefreshAsync(client) : Task.CompletedTask;

    private void OnQueueSelectionChanged(StationQueueRow? row)
    {
        if (row is null) ClearTask(keepMessage: true);
        else if (row.TaskId != TaskDetail?.TaskId)
        {
            Message = null;
            _ = SelectAsync(row.TaskId);
        }
    }

    private async Task SelectAsync(long taskId)
    {
        if (Shell.Client is not { } client) return;
        try
        {
            var task = await client.StationTaskAsync(taskId);
            var job = await client.JobAsync(task.JobId);
            if (client != Shell.Client || Queue.Selected?.TaskId != taskId) return; // the operator selected a different line
            await ShowTaskAsync(client, task, job);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Show($"Cannot read the task: {e.Message}", refusal: true);
        }
    }

    private async Task LoadTaskAsync(ShopClient client, long taskId)
    {
        var task = await client.StationTaskAsync(taskId);
        var job = await client.JobAsync(task.JobId);
        if (client == Shell.Client && TaskDetail?.TaskId == taskId) await ShowTaskAsync(client, task, job);
    }

    private async Task ShowTaskAsync(ShopClient client, StationTask task, JobDetail? job)
    {
        if (task.TaskId != TaskDetail?.TaskId || task.Version != TaskDetail.Version) IsConfirmingComplete = false;
        var sameTask = TaskDetail?.TaskId == task.TaskId;
        _showingPanel = true; // the item list of the panel changes: its selection is set again below
        TaskDetail = task;
        _showingPanel = false;
        if (job is not null) Header.Show(job, keepTyped: true);
        Times.Show(task.Times, task.AllowedActions.Contains(TimeActions.EditTimes), keepTyped: sameTask);
        Date.Show(task, keepTyped: sameTask);
        ShowPanel(task.Panel, sameTask ? SelectedItem?.Id : null);
        await ShowImageAsync(client);
    }

    /// <summary>
    /// The station panel of the line: the weld profile or tooling with the id that was selected, else the first one.
    /// The image that shows stays when the same item is still selected.
    /// </summary>
    private void ShowPanel(StationPanel? panel, string? keepId = null)
    {
        var item = panel?.Items.FirstOrDefault(i => i.Id == keepId) ?? panel?.Items.FirstOrDefault();
        var index = keepId is not null && item?.Id == keepId ? ImageIndex : 0;
        _showingPanel = true;
        SelectedItem = item;
        _showingPanel = false;
        Images = item?.Images ?? panel?.Images ?? [];
        ImageIndex = index < Images.Count ? index : 0;
        if (panel is null) Image.Clear();
    }

    private bool _showingPanel;

    partial void OnSelectedItemChanged(StationItem? value)
    {
        if (_showingPanel) return;
        Images = value?.Images ?? [];
        ImageIndex = 0;
        if (Shell.Client is { } client) _ = ShowImageAsync(client);
    }

    private async Task ShowImageAsync(ShopClient client)
    {
        try
        {
            await Image.ShowAsync(client, Images.Count == 0 ? null : Images[ImageIndex].FileId);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Show($"Cannot read the image: {e.Message}", refusal: true);
        }
    }

    [RelayCommand]
    private Task NextImageAsync() => MoveImageAsync(+1);

    [RelayCommand]
    private Task PreviousImageAsync() => MoveImageAsync(-1);

    private Task MoveImageAsync(int step)
    {
        if (Images.Count < 2 || Shell.Client is not { } client) return Task.CompletedTask;
        ImageIndex = (ImageIndex + step + Images.Count) % Images.Count;
        return ShowImageAsync(client);
    }

    [RelayCommand] private Task StartAsync() => RunAsync(TaskActions.Start, "started");
    [RelayCommand] private Task ResumeAsync() => RunAsync(TaskActions.Resume, "runs again");
    [RelayCommand] private Task PauseAsync() => RunAsync(TaskActions.Pause, "is paused");
    [RelayCommand] private Task CompleteAsync() => RunAsync(TaskActions.Complete, "is complete");

    [RelayCommand]
    private void AskComplete()
    {
        Message = null; // the question takes its place
        PrintQuestion.Offer = null;
        IsConfirmingComplete = true;
    }

    [RelayCommand] private void CancelComplete() => IsConfirmingComplete = false;

    private async Task RunAsync(string action, string doneText)
    {
        if (Shell.Client is not { } client || TaskDetail is not { } task || IsWorking) return;
        IsConfirmingComplete = false;
        PrintQuestion.Offer = null;
        if (Shell.SelectedOperator is not { } person)
        {
            Show("Select an operator first.", refusal: true);
            return;
        }
        IsWorking = true;
        Message = null;
        try
        {
            var result = await client.RunTaskAsync(action, task.TaskId, new TaskCommand(task.Version, person.Id));
            Show($"Job {task.JobId}, {task.ProductId}: {task.ProcessId} {doneText}.", refusal: false);
            PrintQuestion.Offer = result.PrintOffer; // only a Complete has one
            if (TaskDetail?.TaskId == task.TaskId) await ShowTaskAsync(client, result, null);
        }
        catch (TaskRefusedException e)
        {
            Show(e.Message, refusal: true);
            if (e.Current is { } current && TaskDetail?.TaskId == current.TaskId) await ShowTaskAsync(client, current, null);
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
        Date.Message = null; // the newer message takes the place of the older
        IsMessageRefusal = refusal;
        Message = text;
    }

    /// <summary>The screen as it was at the start: the open queue, no filter, no quick find, the default order.</summary>
    [RelayCommand]
    private void Reset()
    {
        ShowCompleted = false;
        Queue.Reset();
    }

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
    partial void OnShowCompletedChanged(bool value) => _ = RefreshAsync(); // a different list, not a filter
}
