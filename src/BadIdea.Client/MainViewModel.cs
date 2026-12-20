using System.Collections.ObjectModel;
using Avalonia.Threading;
using BadIdea.Client.Pages;
using BadIdea.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client;

/// <summary>
/// The frame of the application: the connection to the server, the operator, the lookups that all pages use, and the
/// page switch. A page that a person comes back to is the same object, so it keeps its filter and its selection.
/// </summary>
public partial class MainViewModel : ObservableObject
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);

    private readonly ClientSettings _settings;
    private readonly Dictionary<string, Func<Page>> _pageFactories;
    private readonly Dictionary<string, Page> _pages = [];
    private CancellationTokenSource _connecting = new();
    private string _previousPage = PageKeys.MasterJobQueue;

    public MainViewModel(ClientSettings settings)
    {
        _settings = settings;
        // The pages that exist. A navigation button whose page is here is enabled; each later screen adds one line.
        _pageFactories = new()
        {
            [PageKeys.Settings] = () => new SettingsPage(this),
            [PageKeys.LaserQueue] = () => new LaserQueuePage(this),
            [PageKeys.CutSheetEntry] = () => new CutSheetEntryPage(this),
            [PageKeys.PartEntry] = () => new PartEntryPage(this),
            [PageKeys.JobEntry] = () => new JobEntryPage(this),
            [PageKeys.MasterJobQueue] = () => new MasterJobQueuePage(this),
            [PageKeys.LaserScheduling] = () => new LaserSchedulingPage(this), // UI-09 (#11)
        };
        foreach (var station in Stations.All) // UI-08: Queues > Brake, Weld, Blast, Tap and Finishing (D-07, BR-STATION-09)
        {
            _pageFactories[PageKeys.Queue(Stations.Key(station))] = () => new StationQueuePage(this, station);
            _pageFactories[PageKeys.Scheduling(Stations.Key(station))] = () => new StationSchedulingPage(this, station); // UI-10 (#11)
        }
    }

    public ClientSettings Settings => _settings;

    /// <summary>The connection to the current server. Null while the client connects.</summary>
    public ShopClient? Client { get; private set; }

    /// <summary>The job sheets of this client (UI-11): a PDF file for each request, opened in the PDF program.</summary>
    public Printing.JobSheetPrinter Printer { get; } = new();

    // Connection
    [ObservableProperty] public partial string ConnectionText { get; set; } = "No server is set. Type the address of your server in Settings.";
    [ObservableProperty] public partial bool IsConnected { get; set; }

    /// <summary>The server does not answer, or the connection was lost. The client continues to try.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(NeedsSettings), nameof(ShowConnectionNotice))]
    public partial bool HasConnectionProblem { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(NeedsSettings), nameof(ShowConnectionNotice))]
    public partial bool IsFirstStart { get; set; }

    /// <summary>The operator cannot work, and Settings is the place to correct it.</summary>
    public bool NeedsSettings => IsFirstStart || HasConnectionProblem;
    public bool ShowConnectionNotice => NeedsSettings && CurrentPage is not SettingsPage;

    // Operator and lookups that all pages use
    [ObservableProperty] public partial Operator? SelectedOperator { get; set; }
    public ObservableCollection<Operator> Operators { get; } = [];
    public ObservableCollection<string> OrderStatuses { get; } = [];

    // Pages
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Title), nameof(CurrentPageKey), nameof(ShowConnectionNotice))]
    public partial Page? CurrentPage { get; private set; }

    public string? CurrentPageKey => CurrentPage?.Key;
    public string Title => CurrentPage is { } page ? $"Bad Idea - {page.Title}" : "Bad Idea";

    /// <summary>The pages that were opened, in no order. Each one stays alive.</summary>
    public IEnumerable<Page> OpenPages => _pages.Values;

    public bool HasPage(string? key) => key is not null && _pageFactories.ContainsKey(key);

    /// <summary>The page object for this key. It is made the first time and kept after that.</summary>
    public Page GetPage(string key)
    {
        if (_pages.TryGetValue(key, out var page)) return page;
        page = _pageFactories[key]();
        _pages[key] = page;
        if (Client is { } client && IsConnected) _ = page.RefreshAsync(client);
        return page;
    }

    [RelayCommand(CanExecute = nameof(HasPage))]
    public void OpenPage(string? key)
    {
        if (!HasPage(key) || CurrentPageKey == key) return;
        if (CurrentPage is { } current && current is not SettingsPage) _previousPage = current.Key;
        var page = GetPage(key!);
        CurrentPage = page;
        page.OnShown();
    }

    [RelayCommand] private void OpenSettings() => OpenPage(PageKeys.Settings);

    /// <summary>Leaves Settings: back to the page that was open before.</summary>
    [RelayCommand]
    public void CloseSettings()
    {
        if (CurrentPage is SettingsPage) OpenPage(_previousPage);
    }

    public void Start()
    {
        OpenPage(PageKeys.MasterJobQueue); // BR-SYS-01: the first screen, as in FileMaker
        if (_settings.IsSaved)
        {
            _ = ConnectToAsync(new Uri(_settings.ServerAddress), closeSettings: false);
            return;
        }
        IsFirstStart = true;
        OpenSettings();
    }

    /// <summary>Saves the address and connects to it. Settings closes when the server answers.</summary>
    public async Task ConnectAsync(Uri server, string typedAddress)
    {
        _settings.ServerAddress = typedAddress;
        _settings.Save();
        IsFirstStart = false;
        await ConnectToAsync(server, closeSettings: true);
    }

    private async Task ConnectToAsync(Uri server, bool closeSettings)
    {
        _connecting.Cancel();
        var cancel = (_connecting = new CancellationTokenSource()).Token;
        IsConnected = false;
        HasConnectionProblem = false;
        ConnectionText = $"Connecting to {server}...";
        if (Client is { } old)
        {
            Client = null;
            await old.DisposeAsync();
        }
        Operators.Clear();
        OrderStatuses.Clear();
        foreach (var page in _pages.Values) page.OnServerChanged();

        while (!cancel.IsCancellationRequested)
        {
            var client = new ShopClient(server);
            try
            {
                client.Changed += change => Dispatcher.UIThread.Post(() => OnChanged(client, change));
                client.ConnectionChanged += connected => Dispatcher.UIThread.Post(() => OnConnectionChanged(client, server, connected));
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel))
                {
                    timeout.CancelAfter(ConnectTimeout);
                    await client.StartAsync(timeout.Token);
                }
                await LoadLookupsAsync(client);
                cancel.ThrowIfCancellationRequested();
                Client = client;
                OnConnectionChanged(client, server, true);
                if (closeSettings) CloseSettings();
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
        if (client != Client) return;
        IsConnected = connected;
        HasConnectionProblem = !connected;
        ConnectionText = connected ? $"Connected to {server}" : $"The connection to {server} is lost. Trying again...";
        if (!connected) return;
        foreach (var page in _pages.Values) _ = page.RefreshAsync(client); // changes can occur while the connection is down
    }

    /// <summary>A command on the server changed a list. Each open page that shows the list reads it again.</summary>
    private void OnChanged(ShopClient client, QueueChanged change)
    {
        if (client != Client) return;
        foreach (var page in _pages.Values.Where(p => p.Scopes.Contains(change.Scope)))
            _ = page.RefreshAsync(client);
    }

    private async Task LoadLookupsAsync(ShopClient client)
    {
        var operators = await client.OperatorsAsync();
        var statuses = await client.OrderStatusesAsync();
        Operators.Clear();
        operators.ForEach(Operators.Add);
        OrderStatuses.Clear();
        statuses.ForEach(OrderStatuses.Add);
    }
}
