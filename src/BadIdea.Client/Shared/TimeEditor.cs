using System.ComponentModel;
using System.Globalization;
using BadIdea.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client.Shared;

/// <summary>
/// "Edit Time Worked" of the Laser Queue and of the station queues (OP-TIME-01, BR-TIME-11): the same editor for both.
/// The person selects a record in the Time Worked list and corrects its start, its stop and, at a station, its
/// quantity. The editor cannot add or delete a record, and cannot set the stop of an open record. A save sends the
/// version of the record that the screen shows. After a refusal or a change by a different client, the text that the
/// person typed stays, and the other fields show the new values.
/// </summary>
public partial class TimeEditor : ObservableObject
{
    private readonly MainViewModel _shell;
    private readonly Func<ShopClient, long, TimeEntryEdit, Task> _save;
    private bool _showing; // the selection changes because new records are shown, not because the person chose one

    /// <param name="hasQuantity">True for the time entries of a station task; a laser run has no quantity.</param>
    /// <param name="save">Saves one record; throws <see cref="TimeRefusedException"/> for a refusal.</param>
    public TimeEditor(MainViewModel shell, bool hasQuantity, Func<ShopClient, long, TimeEntryEdit, Task> save)
    {
        _shell = shell;
        HasQuantity = hasQuantity;
        _save = save;
        shell.PropertyChanged += OnShellChanged;
    }

    /// <summary>A record was saved or refused: the screen reads its task or job again.</summary>
    public event Func<Task>? Changed;

    public bool HasQuantity { get; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanOpen))]
    public partial IReadOnlyList<ITimeEntry> Entries { get; private set; } = [];

    /// <summary>The server permits the edit (edit_times in allowed_actions).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanOpen))]
    public partial bool IsAllowed { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanOpen), nameof(CanSave))]
    public partial bool IsOpen { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanSave), nameof(IsSelectedOpen))]
    public partial ITimeEntry? Selected { get; set; }

    [ObservableProperty] public partial string StartText { get; set; } = "";
    [ObservableProperty] public partial string StopText { get; set; } = "";
    [ObservableProperty] public partial string QuantityText { get; set; } = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanSave))]
    public partial bool IsWorking { get; private set; }

    [ObservableProperty] public partial string? Message { get; set; }
    [ObservableProperty] public partial bool IsMessageRefusal { get; set; }

    /// <summary>The button "Edit Time Worked" shows only when the server permits the edit and there is a record.</summary>
    public bool CanOpen => IsAllowed && !IsOpen && Entries.Count > 0;

    public bool CanSave => IsOpen && Selected is not null && !IsWorking && _shell.IsConnected;

    /// <summary>The selected record is still open: Pause or Complete sets its stop, so the stop field is read-only.</summary>
    public bool IsSelectedOpen => Selected is { TimeStop: null };

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsConnected)) OnPropertyChanged(nameof(CanSave));
    }

    /// <summary>
    /// Shows the records of a task or a job. With keepTyped (the same task or job), the selected record stays and a
    /// field that the person changed keeps its text; the other fields show the new values.
    /// </summary>
    public void Show(IReadOnlyList<ITimeEntry> entries, bool allowed, bool keepTyped)
    {
        var shown = Selected;
        var typed = keepTyped && shown is not null ? TypedFields(shown) : [];
        var selected = keepTyped ? entries.FirstOrDefault(e => e.Id == shown?.Id) : null;
        if (!keepTyped) Message = null;
        _showing = true;
        Entries = entries;
        IsAllowed = allowed;
        if (!allowed || !keepTyped) IsOpen = false; // a different task or job, or the edit is no longer permitted
        Selected = selected ?? (IsOpen ? entries.FirstOrDefault() : null);
        _showing = false;
        Fill(typed);
    }

    public void Clear() => Show([], allowed: false, keepTyped: false);

    private HashSet<string> TypedFields(ITimeEntry entry)
    {
        var typed = new HashSet<string>();
        if (StartText.Trim() != Text(entry.TimeStart)) typed.Add(nameof(StartText));
        if (StopText.Trim() != Text(entry.TimeStop)) typed.Add(nameof(StopText));
        if (QuantityText.Trim() != (entry.Quantity?.ToString(CultureInfo.CurrentCulture) ?? "")) typed.Add(nameof(QuantityText));
        return typed;
    }

    private void Fill(HashSet<string> typed)
    {
        if (!typed.Contains(nameof(StartText))) StartText = Text(Selected?.TimeStart);
        if (!typed.Contains(nameof(StopText))) StopText = Text(Selected?.TimeStop);
        if (!typed.Contains(nameof(QuantityText))) QuantityText = Selected?.Quantity?.ToString(CultureInfo.CurrentCulture) ?? "";
    }

    /// <summary>A time as the person reads and types it: local time with seconds, in the format of the computer.</summary>
    public static string Text(DateTime? utc) => utc?.ToLocalTime().ToString("G", CultureInfo.CurrentCulture) ?? "";

    partial void OnSelectedChanged(ITimeEntry? value)
    {
        if (_showing) return;
        Message = null;
        Fill([]);
    }

    [RelayCommand]
    private void Open()
    {
        if (!IsAllowed) return;
        Message = null;
        IsOpen = true;
        Selected ??= Entries.FirstOrDefault();
    }

    [RelayCommand]
    private void Close()
    {
        IsOpen = false;
        Message = null;
        Fill([]);
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (_shell.Client is not { } client || Selected is not { } entry || IsWorking) return;
        if (Read(entry) is not { } edit) return;
        IsWorking = true;
        Message = null;
        try
        {
            await _save(client, entry.Id, edit);
            Show("The time record is saved.", refusal: false);
            StartText = Text(edit.TimeStart); // the saved values, so that a new list does not count them as typed
            StopText = Text(edit.TimeStop);
        }
        catch (TimeRefusedException e)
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
        if (Changed is { } changed) await changed();
    }

    /// <summary>The typed values. A field that the person did not change keeps the exact value of the record.</summary>
    private TimeEntryEdit? Read(ITimeEntry entry)
    {
        var example = Text(DateTime.UtcNow.AddMinutes(-5));
        if (!ReadTime(StartText, entry.TimeStart, out var start) || start is null)
        {
            Show($"The start must be a date and a time, for example {example}.", refusal: true);
            return null;
        }
        DateTime? stop = null;
        if (!IsSelectedOpen && !ReadTime(StopText, entry.TimeStop, out stop))
        {
            Show($"The stop must be a date and a time, for example {example}.", refusal: true);
            return null;
        }
        int? quantity = null;
        if (HasQuantity && QuantityText.Trim() != "")
        {
            if (!int.TryParse(QuantityText.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var number))
            {
                Show("The quantity must be a whole number.", refusal: true);
                return null;
            }
            quantity = number;
        }
        return new TimeEntryEdit(entry.Version, start, stop, quantity);
    }

    private static bool ReadTime(string text, DateTime? value, out DateTime? result)
    {
        result = null;
        if (text.Trim() == Text(value)) { result = value; return true; }
        if (text.Trim() == "") return true;
        if (!DateTime.TryParse(text.Trim(), CultureInfo.CurrentCulture, DateTimeStyles.AssumeLocal, out var local)) return false;
        result = local.ToUniversalTime();
        return true;
    }

    private void Show(string text, bool refusal)
    {
        IsMessageRefusal = refusal;
        Message = text;
    }
}
