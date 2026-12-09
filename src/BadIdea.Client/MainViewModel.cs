using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using BadIdea.Client.Records;
using BadIdea.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client;

public partial class MainViewModel(ClientSettings settings) : ObservableObject
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);

    private readonly SemaphoreSlim _refreshLock = new(1);
    private ShopClient? _client;
    private CancellationTokenSource _connecting = new();
    private bool _loadedCompleted;
    private long? _imageFileId;

    // Connection and operator
    [ObservableProperty] public partial string ConnectionText { get; set; } = "No server is set. Type the address of your server in Settings.";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanAct))] public partial bool IsConnected { get; set; }

    /// <summary>The server does not answer, or the connection was lost. The client continues to try.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(NeedsSettings), nameof(ShowConnectionNotice))]
    public partial bool HasConnectionProblem { get; set; }

    /// <summary>The operator cannot work, and Settings is the place to correct it.</summary>
    public bool NeedsSettings => IsFirstStart || HasConnectionProblem;
    public bool ShowConnectionNotice => NeedsSettings && !IsSettingsOpen;

    // Settings screen. ServerAddress is the typed text; it becomes the saved address only with Connect.
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowConnectionNotice))]
    public partial bool IsSettingsOpen { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(NeedsSettings), nameof(ShowConnectionNotice))]
    public partial bool IsFirstStart { get; set; }

    [ObservableProperty] public partial string ServerAddress { get; set; } = settings.ServerAddress;
    [ObservableProperty] public partial string? AddressResult { get; set; }
    [ObservableProperty] public partial bool IsAddressResultBad { get; set; }

    [ObservableProperty] public partial Operator? SelectedOperator { get; set; }
    public ObservableCollection<Operator> Operators { get; } = [];

    // Filters and list
    [ObservableProperty] public partial string FilterJobId { get; set; } = "";
    [ObservableProperty] public partial string FilterProduct { get; set; } = "";
    [ObservableProperty] public partial string? FilterStatus { get; set; }
    [ObservableProperty] public partial bool ShowCompleted { get; set; }
    public ObservableCollection<string> Statuses { get; } = [];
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

    [ObservableProperty] public partial Bitmap? CutSheetImage { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanAct))] public partial bool IsWorking { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanPause), nameof(CanComplete))]
    public partial bool IsConfirmingComplete { get; set; }

    // Result of the last command
    [ObservableProperty, NotifyPropertyChangedFor(nameof(BlockedNote))] public partial string? Message { get; set; }
    [ObservableProperty] public partial bool IsMessageRefusal { get; set; }

    public bool CanAct => IsConnected && !IsWorking;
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

    public void Start()
    {
        Queue.Filter = MatchesFilters;
        Queue.ClearingFilters += ClearFilterFields;
        Queue.SelectionChanged += OnQueueSelectionChanged;
        if (settings.IsSaved)
        {
            _ = ConnectToAsync(new Uri(settings.ServerAddress), closeSettings: false);
            return;
        }
        IsFirstStart = true;
        OpenSettings();
    }

    [RelayCommand]
    private void OpenSettings()
    {
        if (IsSettingsOpen) return;
        ServerAddress = settings.ServerAddress;
        AddressResult = null;
        IsSettingsOpen = true;
    }

    [RelayCommand] private void CloseSettings() => IsSettingsOpen = false;

    /// <summary>Tells if the typed address answers. The connection and the saved address do not change.</summary>
    [RelayCommand]
    private async Task TestAddressAsync()
    {
        if (ReadTypedAddress() is not { } server) return;
        var typed = ServerAddress;
        ShowAddressResult("Testing...", bad: false);
        var reason = await ShopClient.TestAsync(server);
        if (typed == ServerAddress) ShowAddressResult(reason ?? $"The server at {server} answers.", bad: reason is not null);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ConnectAsync()
    {
        if (ReadTypedAddress() is not { } server) return;
        settings.ServerAddress = ServerAddress.Trim();
        settings.Save();
        AddressResult = null;
        IsFirstStart = false;
        await ConnectToAsync(server, closeSettings: true);
    }

    private Uri? ReadTypedAddress()
    {
        if (ClientSettings.ParseAddress(ServerAddress) is { } server) return server;
        ShowAddressResult("The address must start with http:// or https://, for example http://192.168.1.20:5080", bad: true);
        return null;
    }

    private void ShowAddressResult(string text, bool bad)
    {
        IsAddressResultBad = bad;
        AddressResult = text;
    }

    partial void OnServerAddressChanged(string value) => AddressResult = null; // the result was for the old text

    private async Task ConnectToAsync(Uri server, bool closeSettings)
    {
        _connecting.Cancel();
        var cancel = (_connecting = new CancellationTokenSource()).Token;
        IsConnected = false;
        HasConnectionProblem = false;
        ConnectionText = $"Connecting to {server}...";
        if (_client is { } old)
        {
            _client = null;
            await old.DisposeAsync();
        }
        Clear();

        while (!cancel.IsCancellationRequested)
        {
            var client = new ShopClient(server);
            try
            {
                client.Changed += () => Dispatcher.UIThread.Post(() => _ = RefreshAsync());
                client.ConnectionChanged += connected => Dispatcher.UIThread.Post(() => OnConnectionChanged(client, server, connected));
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel))
                {
                    timeout.CancelAfter(ConnectTimeout);
                    await client.StartAsync(timeout.Token);
                }
                await LoadLookupsAsync(client);
                cancel.ThrowIfCancellationRequested();
                _client = client;
                OnConnectionChanged(client, server, true);
                if (closeSettings) IsSettingsOpen = false;
                return;
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or IOException)
            {
                await client.DisposeAsync();
                if (cancel.IsCancellationRequested) return;
                HasConnectionProblem = true;
                ConnectionText = $"No server answers at {server}. Trying again...";
            }
            await Task.Delay(RetryDelay, cancel).ContinueWith(_ => { }, TaskScheduler.Default);
        }
    }

    private void OnConnectionChanged(ShopClient client, Uri server, bool connected)
    {
        if (client != _client) return;
        IsConnected = connected;
        HasConnectionProblem = !connected;
        ConnectionText = connected ? $"Connected to {server}" : $"The connection to {server} is lost. Trying again...";
        if (connected) _ = RefreshAsync(); // changes can occur while the connection is down
    }

    private async Task LoadLookupsAsync(ShopClient client)
    {
        var operators = await client.OperatorsAsync();
        var statuses = await client.OrderStatusesAsync();
        Operators.Clear();
        operators.ForEach(Operators.Add);
        Statuses.Clear();
        statuses.ForEach(Statuses.Add);
    }

    private void Clear()
    {
        Operators.Clear();
        Statuses.Clear();
        Queue.Clear();
        ClearJob();
    }

    private void ClearJob()
    {
        Job = null;
        _imageFileId = null;
        CutSheetImage = null;
        Message = null;
    }

    /// <summary>Reads the list and the selected job again. The selection stays.</summary>
    private async Task RefreshAsync()
    {
        if (_client is not { } client) return;
        await _refreshLock.WaitAsync();
        try
        {
            var completed = ShowCompleted;
            var rows = await client.LaserQueueAsync(completed);
            if (client != _client) return;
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

    private void OnQueueSelectionChanged(LaserQueueRow? row)
    {
        if (row is null) ClearJob();
        else if (row.JobId != Job?.JobId)
        {
            Message = null;
            _ = SelectAsync(row.JobId);
        }
    }

    private async Task SelectAsync(int jobId)
    {
        if (_client is not { } client) return;
        try
        {
            var job = await client.JobAsync(jobId);
            if (client != _client || Queue.Selected?.JobId != jobId) return; // the operator selected a different job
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
        if (client == _client && Job?.JobId == jobId && job.Version >= Job.Version) await ShowJobAsync(client, job);
    }

    private async Task ShowJobAsync(ShopClient client, JobDetail job)
    {
        if (job.JobId != Job?.JobId || job.Version != Job.Version) IsConfirmingComplete = false;
        // The laser became free or got a different job: the old refusal is no longer true.
        if (Job?.Blocked?.Detail is { } reason && reason == Message && reason != job.Blocked?.Detail) Message = null;
        Job = job;
        if (job.CutSheetImageFileId == _imageFileId) return;
        _imageFileId = job.CutSheetImageFileId;
        CutSheetImage = null;
        if (_imageFileId is not { } fileId) return;
        var image = new Bitmap(new MemoryStream(await client.FileAsync(fileId)));
        if (_imageFileId == fileId) CutSheetImage = image;
    }

    [RelayCommand] private Task StartAsync() => RunAsync(LaserActions.Start, "The laser started");
    [RelayCommand] private Task ResumeAsync() => RunAsync(LaserActions.Resume, "The laser runs again");
    [RelayCommand] private Task PauseAsync() => RunAsync(LaserActions.Pause, "Paused");
    [RelayCommand] private Task CompleteAsync() => RunAsync(LaserActions.Complete, "The laser step is complete");
    [RelayCommand]
    private void AskComplete()
    {
        Message = null; // the question takes its place
        IsConfirmingComplete = true;
    }

    [RelayCommand] private void CancelComplete() => IsConfirmingComplete = false;

    private async Task RunAsync(string action, string doneText)
    {
        if (_client is not { } client || Job is not { } job || IsWorking) return;
        IsConfirmingComplete = false;
        if (SelectedOperator is null)
        {
            Show("Select an operator first.", refusal: true);
            return;
        }
        IsWorking = true;
        Message = null;
        try
        {
            var result = await client.RunAsync(action, job.JobId, new LaserCommand(job.Version, SelectedOperator.Id));
            Show($"Job {job.JobId}: {doneText}.", refusal: false);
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
