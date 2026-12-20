using System.ComponentModel;
using BadIdea.Client.Records;
using BadIdea.Client.Shared;
using BadIdea.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client.Pages;

/// <summary>UI-07 Laser Queue: the jobs whose next step is the laser, and the commands start, pause, resume and complete.</summary>
public partial class LaserQueuePage : Page
{
    private readonly SemaphoreSlim _refreshLock = new(1);
    private bool _loadedCompleted;

    public LaserQueuePage(MainViewModel shell) : base(shell, PageKeys.LaserQueue)
    {
        Queue.Filter = MatchesFilters;
        Queue.ClearingFilters += ClearFilterFields;
        Queue.SelectionChanged += OnQueueSelectionChanged;
        shell.PropertyChanged += OnShellChanged;
        // Job Detail: Status (the list of the laser screen, BR-JOB-10), Due Date, Priority and Shipping (UI-07).
        Header = new JobHeaderEditor(shell, StatusScreens.Queue);
        Header.Changed += RefreshAsync;
        Times = new TimeEditor(shell, hasQuantity: false, (client, id, edit) => client.EditLaserRunAsync(id, edit));
        Times.Changed += RefreshAsync;
        PrintQuestion = new Printing.SheetQuestion(shell, Show);
        Schedule = new LaserScheduleEditor(shell);
        Schedule.Changed += RefreshAsync;
        // One message line at a time: a message of the schedule editor takes the place of the message of a command (see Show).
        Schedule.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(LaserScheduleEditor.Message) && Schedule.Message is not null) Message = null; };
    }

    /// <summary>The laser and the laser date of the job (OP-SCHED-01, #11), while the server permits the edit.</summary>
    public LaserScheduleEditor Schedule { get; }

    /// <summary>The laser runs of the job and "Edit Time Worked" (OP-TIME-01, #10): after the laser step is complete.</summary>
    public TimeEditor Times { get; }

    /// <summary>The Job Detail panel: the selected job and the edits of its header.</summary>
    public JobHeaderEditor Header { get; }

    /// <summary>The question "Print the job sheet?" after a Complete of this screen (BR-SYS-02, D-13).</summary>
    public Printing.SheetQuestion PrintQuestion { get; }

    public override string Title => "Laser Queue";
    public override IReadOnlySet<string> Scopes { get; } = new HashSet<string> { ChangeScopes.Laser };

    // Filters and list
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
        NoRecordsText = "No laser jobs ready.",
    };

    // Selected job
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart), nameof(CanResume), nameof(CanPause), nameof(CanComplete), nameof(IsLaserComplete), nameof(BlockedNote))]
    public partial JobDetail? Job { get; set; }

    public StoredImage CutSheetImage { get; } = new();

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanAct))] public partial bool IsWorking { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanPause), nameof(CanComplete))]
    public partial bool IsConfirmingComplete { get; set; }

    // Result of the last command
    [ObservableProperty, NotifyPropertyChangedFor(nameof(BlockedNote))] public partial string? Message { get; set; }
    [ObservableProperty] public partial bool IsMessageRefusal { get; set; }

    public bool CanAct => Shell.IsConnected && !IsWorking;
    public bool CanStart => Offers(LaserActions.Start);
    public bool CanResume => Offers(LaserActions.Resume);
    public bool CanPause => Offers(LaserActions.Pause) && !IsConfirmingComplete;
    public bool CanComplete => Offers(LaserActions.Complete) && !IsConfirmingComplete;
    public bool IsLaserComplete => Job?.LaserStatus == TaskStates.Completed;

    /// <summary>Tells the operator before a command that the laser is busy. Not shown when the refusal has the same text.</summary>
    public string? BlockedNote => Job?.Blocked?.Detail is { } detail && detail != Message ? detail : null;

    /// <summary>
    /// The button shows when the server permits the action, and also when only a busy or missing laser prevents it.
    /// FileMaker hid the button in that case. Here the operator can press it, and the server gives the reason.
    /// </summary>
    private bool Offers(string action) => Job is { } job && (job.AllowedActions.Contains(action) || job.Blocked?.Action == action);

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsConnected)) OnPropertyChanged(nameof(CanAct));
    }

    public override void OnServerChanged()
    {
        Queue.Clear();
        ClearJob(keepMessage: false);
        Header.OnServerChanged();
        PrintQuestion.Offer = null;
        Schedule.OnServerChanged();
    }

    /// <param name="keepMessage">True when the job left the list (for example a complete or a cancel): its message stays.</param>
    private void ClearJob(bool keepMessage)
    {
        Job = null;
        Header.Show(null, keepTyped: false);
        Times.Clear();
        Schedule.Clear();
        CutSheetImage.Clear();
        if (!keepMessage) Message = null;
    }

    /// <summary>Reads the list and the selected job again. The selection stays.</summary>
    public override async Task RefreshAsync(ShopClient client)
    {
        await _refreshLock.WaitAsync();
        try
        {
            await Header.LoadChoicesAsync(client); // before a job shows: its lists must have its values
            var completed = ShowCompleted;
            var rows = await client.LaserQueueAsync(completed);
            if (client != Shell.Client) return;
            Queue.Load(rows, isNewList: completed != _loadedCompleted);
            _loadedCompleted = completed;
            if (Job is { } job) await LoadJobAsync(client, job.JobId);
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

    private void OnQueueSelectionChanged(LaserQueueRow? row)
    {
        if (row is null) ClearJob(keepMessage: true);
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
            var job = await client.JobAsync(jobId);
            if (client != Shell.Client || Queue.Selected?.JobId != jobId) return; // the operator selected a different job
            await ShowJobAsync(client, job);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Show($"Cannot read job {jobId}: {e.Message}", refusal: true);
        }
    }

    private async Task LoadJobAsync(ShopClient client, int jobId)
    {
        var job = await client.JobAsync(jobId);
        if (client == Shell.Client && Job?.JobId == jobId && job.Version >= Job.Version) await ShowJobAsync(client, job);
    }

    private async Task ShowJobAsync(ShopClient client, JobDetail job)
    {
        if (job.JobId != Job?.JobId || job.Version != Job.Version) IsConfirmingComplete = false;
        // The laser became free or got a different job: the old refusal is no longer true.
        if (Job?.Blocked?.Detail is { } reason && reason == Message && reason != job.Blocked?.Detail) Message = null;
        var sameJob = Job?.JobId == job.JobId;
        Job = job;
        Header.Show(job, keepTyped: true);
        Times.Show(job.LaserRuns, job.AllowedActions.Contains(TimeActions.EditTimes), keepTyped: sameJob);
        await Schedule.ShowAsync(client, job, keepTyped: sameJob);
        await CutSheetImage.ShowAsync(client, job.CutSheetImageFileId);
    }

    [RelayCommand] private Task StartAsync() => RunAsync(LaserActions.Start, "The laser started");
    [RelayCommand] private Task ResumeAsync() => RunAsync(LaserActions.Resume, "The laser runs again");
    [RelayCommand] private Task PauseAsync() => RunAsync(LaserActions.Pause, "Paused");
    [RelayCommand] private Task CompleteAsync() => RunAsync(LaserActions.Complete, "The laser step is complete");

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
        if (Shell.Client is not { } client || Job is not { } job || IsWorking) return;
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
            var result = await client.RunAsync(action, job.JobId, new LaserCommand(job.Version, person.Id));
            Show($"Job {job.JobId}: {doneText}.", refusal: false);
            PrintQuestion.Offer = result.PrintOffer; // only a Complete has one
            if (Job?.JobId == job.JobId) await ShowJobAsync(client, result);
        }
        catch (RefusedException e)
        {
            Show(e.Message, refusal: true);
            if (e.Current is { } current && Job?.JobId == current.JobId) await ShowJobAsync(client, current);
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
        Schedule.Message = null; // the newer message takes the place of the older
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
    partial void OnShowCompletedChanged(bool value) => _ = RefreshAsync(); // a different list, not a filter
}
