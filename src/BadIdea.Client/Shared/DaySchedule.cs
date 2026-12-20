using System.Collections.ObjectModel;
using System.Globalization;
using BadIdea.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client.Shared;

/// <summary>A row of the day list. Second is the laser status (UI-09) or the product (UI-10).</summary>
public record DayRow(DayItem Item, string? Second)
{
    public object Key => Item.TaskId is { } task ? task : Item.JobId;
}

/// <summary>
/// The day panel of both scheduling screens (OP-SCHED-03): a day with Previous day and Next day, on the laser screen
/// also the laser, the work of that day and its total. The list and the total always use the same day and laser
/// (OD-06-08). A total of 8:00 or more is a full day (D-42): dark red, and the text "over 8 h".
/// </summary>
public partial class DaySchedule : ObservableObject
{
    private readonly MainViewModel _shell;
    private readonly Func<ShopClient, DateOnly, string?, Task<ScheduleDay>> _load;
    private readonly Func<DayItem, string?> _second;
    private readonly SemaphoreSlim _loadLock = new(1);
    private bool _selecting;
    private ShopClient? _shopDayOf; // the server whose shop day the panel has read
    private bool _dayMoved;         // the person picked a day: the panel keeps it
    private bool _settingShopDay;

    /// <param name="title">"Laser Schedule" or "Brake Schedule".</param>
    /// <param name="hasResource">True on the laser screen: the person picks the laser.</param>
    /// <param name="secondHead">The full name of the second column: its tooltip.</param>
    /// <param name="secondLabel">The header of the second column, short enough for the panel at 1024x700.</param>
    public DaySchedule(MainViewModel shell, string title, bool hasResource, string secondHead, string secondLabel, string descriptionHead,
        Func<DayItem, string?> second, Func<ShopClient, DateOnly, string?, Task<ScheduleDay>> load)
    {
        _shell = shell;
        _load = load;
        _second = second;
        Title = title;
        HasResource = hasResource;
        SecondHead = secondHead;
        SecondLabel = secondLabel;
        DescriptionHead = descriptionHead;
    }

    public string Title { get; }
    public bool HasResource { get; }
    public string SecondHead { get; }
    public string SecondLabel { get; }
    public string DescriptionHead { get; }

    /// <summary>The day. At the start the shop's today, from the server (#11): not the day of this computer.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SelectedDate), nameof(TotalLabel), nameof(DateText))]
    public partial DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    /// <summary>For the date picker.</summary>
    public DateTime? SelectedDate
    {
        get => Date.ToDateTime(TimeOnly.MinValue);
        set
        {
            if (value is { } day) Date = DateOnly.FromDateTime(day);
        }
    }

    /// <summary>The lasers (vlLaserAll), on the laser screen.</summary>
    public ObservableCollection<string> Resources { get; } = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(TotalLabel))] public partial string? Resource { get; set; }

    public ObservableCollection<DayRow> Rows { get; } = [];

    [ObservableProperty] public partial DayRow? Selected { get; set; }

    /// <summary>The day that the list and the total show. Null before the first read.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TotalText), nameof(IsFull), nameof(EmptyText), nameof(TotalName))]
    public partial ScheduleDay? Day { get; private set; }

    [ObservableProperty] public partial string? Error { get; private set; }

    public string DateText => Date.ToString("ddd, MMM d, yyyy", CultureInfo.CurrentCulture);

    public string TotalLabel => $"Total Time for {Format.DateText(Date)}" + (HasResource && Resource is { } laser ? $" for {laser}" : "");

    public string TotalText => Day is { } day ? Format.Duration.Convert(day.TotalSeconds, typeof(string), null, CultureInfo.CurrentCulture) as string ?? "" : "";

    public bool IsFull => Day?.Full == true;

    /// <summary>For a screen reader: the total, and "over 8 hours" when the day is full (not the color only).</summary>
    public string TotalName => $"{TotalLabel}: {TotalText}{(IsFull ? ", over 8 hours" : "")}";

    /// <summary>"Nothing scheduled on 4/17/2024." for an empty day (UI-09, UI-10).</summary>
    public string? EmptyText => Day is { Items.Count: 0 } day
        ? $"Nothing scheduled on {Format.DateText(day.Date)}{(HasResource ? $" for {day.Resource}" : "")}."
        : null;

    /// <summary>The person selected a row: the screen shows its job (UI-09) or its task (UI-10).</summary>
    public event Action<DayItem>? RowSelected;

    [RelayCommand] private void PreviousDay() => Date = Date.AddDays(-1);
    [RelayCommand] private void NextDay() => Date = Date.AddDays(1);

    /// <summary>The lasers, once for each server. The first one is the laser at the start.</summary>
    public async Task LoadResourcesAsync(ShopClient client)
    {
        if (!HasResource || Resources.Count > 0) return;
        var lasers = await client.LasersAsync();
        if (client != _shell.Client) return;
        foreach (var laser in lasers) Resources.Add(laser);
        Resource ??= Resources.FirstOrDefault();
    }

    /// <summary>Reads the day again. The selected row stays selected while it is in the list.</summary>
    public async Task RefreshAsync(ShopClient client)
    {
        await _loadLock.WaitAsync();
        try
        {
            if (_shopDayOf != client)
            {
                var shop = await client.ShopDayAsync();
                if (client != _shell.Client) return;
                _shopDayOf = client;
                if (!_dayMoved)
                {
                    _settingShopDay = true;
                    Date = shop.Date;
                    _settingShopDay = false;
                }
            }
            var (date, resource) = (Date, Resource);
            if (HasResource && resource is null)
            {
                Show(null);
                return;
            }
            var day = await _load(client, date, resource);
            if (client != _shell.Client || date != Date || resource != Resource) return; // the person moved on: a newer read follows
            Error = null;
            Show(day);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Error = $"Cannot read the schedule: {e.Message}";
        }
        finally
        {
            _loadLock.Release();
        }
    }

    public void OnServerChanged()
    {
        Show(null);
        Resources.Clear();
        Resource = null;
        Error = null;
        _shopDayOf = null; // the new server's day
        _dayMoved = false;
    }

    private void Show(ScheduleDay? day)
    {
        var key = Selected?.Key;
        _selecting = true;
        Rows.Clear();
        foreach (var item in day?.Items ?? []) Rows.Add(new DayRow(item, _second(item)));
        Selected = Rows.FirstOrDefault(r => r.Key.Equals(key));
        _selecting = false;
        Day = day;
    }

    private Task RefreshAsync() => _shell.Client is { } client ? RefreshAsync(client) : Task.CompletedTask;

    partial void OnDateChanged(DateOnly value)
    {
        if (_settingShopDay) return; // the read of the day follows in the same refresh
        _dayMoved = true;
        _ = RefreshAsync();
    }
    partial void OnResourceChanged(string? value) => _ = RefreshAsync();

    partial void OnSelectedChanged(DayRow? value)
    {
        if (!_selecting && value is not null) RowSelected?.Invoke(value.Item);
    }
}
