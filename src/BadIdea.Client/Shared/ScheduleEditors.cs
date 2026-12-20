using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using BadIdea.Client.Pages;
using BadIdea.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client.Shared;

/// <summary>
/// The common part of the schedule edits: the message, the busy state and the date text. A field is enabled only when
/// the server permits the edit (allowed_actions). After a refusal, the typed value stays and the screen reads the
/// record again; the next save sends the new version.
/// </summary>
public abstract partial class ScheduleEditorBase : ObservableObject
{
    private readonly SemaphoreSlim _saveLock = new(1);

    protected ScheduleEditorBase(MainViewModel shell)
    {
        Shell = shell;
        shell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.IsConnected)) OnEditStateChanged();
        };
    }

    protected MainViewModel Shell { get; }

    /// <summary>The record changes because the screen shows it, not because the person changed a field.</summary>
    protected bool Showing { get; set; }

    [ObservableProperty] public partial string? Message { get; set; }
    [ObservableProperty] public partial bool IsMessageRefusal { get; set; }

    [ObservableProperty] public partial bool IsWorking { get; private set; }

    /// <summary>An edit was saved or refused: the screen reads its lists and the record again.</summary>
    public event Func<Task>? Changed;

    protected bool CanWrite => Shell.IsConnected && !IsWorking;

    protected abstract void OnEditStateChanged();

    partial void OnIsWorkingChanged(bool value) => OnEditStateChanged();

    /// <summary>A date for the server, or false with a message. Empty text clears the date.</summary>
    protected bool TryDate(string text, out DateOnly? date)
    {
        date = null;
        if (text.Trim() == "") return true;
        if (DateOnly.TryParse(text.Trim(), CultureInfo.CurrentCulture, out var value))
        {
            date = value;
            return true;
        }
        Show($"The date must be a date, for example {Format.DateText(DateOnly.FromDateTime(DateTime.Today))}.", refusal: true);
        return false;
    }

    /// <summary>
    /// Runs one save: one at a time, with the message and the Changed event after it. A save that waits for the one
    /// before it checks again whether a value changed: Enter saves, and the box then loses the focus while it is
    /// disabled. The save shows the answer of the server at once, so the next save has the new version.
    /// </summary>
    /// <param name="save">Null when a value is not valid (the message is there).</param>
    protected async Task RunSaveAsync(Func<bool> changed, Func<ShopClient, Task<string?>> save)
    {
        await _saveLock.WaitAsync();
        try
        {
            if (Shell.Client is not { } client || !changed()) return;
            IsWorking = true;
            try
            {
                if (await save(client) is not { } done) return;
                Show(done, refusal: false);
            }
            catch (ScheduleRefusedException e)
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
        finally
        {
            _saveLock.Release();
        }
        if (Changed is { } handler) await handler();
    }

    protected void Show(string text, bool refusal)
    {
        IsMessageRefusal = refusal;
        Message = text;
    }
}

/// <summary>
/// OP-SCHED-01 on the laser screens (UI-07 Laser Detail and UI-09 Laser Details): the laser of the job, from the lasers
/// with a program file for its cut sheet (BR-JOB-04), and the laser date. The laser saves when it changes; the date
/// saves when the person leaves the box or presses Enter.
/// </summary>
public partial class LaserScheduleEditor(MainViewModel shell) : ScheduleEditorBase(shell)
{
    private string? _choicesSheet;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanEditLaser), nameof(CanEditDate))]
    public partial JobDetail? Job { get; private set; }

    /// <summary>The lasers with a program file for the cut sheet of the job (vlLaserAvailable).</summary>
    public ObservableCollection<string> LaserChoices { get; } = [];

    [ObservableProperty] public partial string? LaserId { get; set; }
    [ObservableProperty] public partial string LaserDate { get; set; } = "";

    public bool CanEditLaser => Job?.AllowedActions.Contains(ScheduleActions.SetLaser) == true && CanWrite;
    public bool CanEditDate => Job?.AllowedActions.Contains(ScheduleActions.SetLaserDate) == true && CanWrite;

    protected override void OnEditStateChanged()
    {
        OnPropertyChanged(nameof(CanEditLaser));
        OnPropertyChanged(nameof(CanEditDate));
    }

    /// <summary>
    /// Shows the job. With keepTyped, for the same job, a field that the person changed and that is not saved keeps its
    /// value. The laser list is read again when the cut sheet changes.
    /// </summary>
    public async Task ShowAsync(ShopClient client, JobDetail? job, bool keepTyped)
    {
        if (job?.CutSheetId != _choicesSheet)
        {
            var choices = job?.CutSheetId is { } sheet ? await client.LasersForCutSheetAsync(sheet) : [];
            if (client != Shell.Client) return;
            Showing = true;
            LaserChoices.Clear();
            foreach (var laser in choices) LaserChoices.Add(laser);
            Showing = false;
            _choicesSheet = job?.CutSheetId;
        }
        var typed = keepTyped && Job is { } shown && job?.JobId == shown.JobId;
        var keepLaser = typed && LaserId != Job!.LaserId;
        var keepDate = typed && LaserDate.Trim() != Format.DateText(Job!.LaserScheduleDate);
        if (job is not null && job.JobId != Job?.JobId) Message = null;
        Showing = true;
        Job = job;
        // The list must contain the laser of the job, or it would clear the selection (and that would save).
        if (job?.LaserId is { } current && !LaserChoices.Contains(current)) LaserChoices.Add(current);
        if (!keepLaser) LaserId = job?.LaserId;
        if (!keepDate) LaserDate = Format.DateText(job?.LaserScheduleDate);
        Showing = false;
    }

    public void Clear()
    {
        Showing = true;
        Job = null;
        LaserId = null;
        LaserDate = "";
        Message = null;
        Showing = false;
    }

    public void OnServerChanged()
    {
        Clear();
        LaserChoices.Clear();
        _choicesSheet = null;
    }

    /// <summary>OP-SCHED-01 with the version that the screen read. Nothing happens when no field changed.</summary>
    [RelayCommand]
    public Task SaveAsync() => RunSaveAsync(
        () => Job is { } job && (LaserId != job.LaserId || LaserDate.Trim() != Format.DateText(job.LaserScheduleDate)),
        async client =>
        {
            var job = Job!;
            if (!TryDate(LaserDate, out var date)) return null;
            var saved = await client.SetLaserScheduleAsync(job.JobId, new LaserScheduleEdit(job.Version, LaserId, date));
            await ShowAsync(client, saved, keepTyped: false);
            return $"Job {job.JobId}: {(saved.LaserId is null ? "no laser" : saved.LaserId)}, " +
                   $"{(saved.LaserScheduleDate is { } day ? Format.DateText(day) : "no laser date")}.";
        });

    partial void OnLaserIdChanged(string? value)
    {
        if (!Showing) _ = SaveAsync();
    }
}

/// <summary>
/// OP-SCHED-02 on the station screens (UI-08 and UI-10): the date of the station task. It saves when the person leaves
/// the box or presses Enter. A completed task has no edit (the server does not offer it).
/// </summary>
public partial class TaskDateEditor(MainViewModel shell) : ScheduleEditorBase(shell)
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanEdit))]
    public partial StationTask? Task { get; private set; }

    [ObservableProperty] public partial string Date { get; set; } = "";

    public bool CanEdit => Task?.AllowedActions.Contains(ScheduleActions.SetTaskDate) == true && CanWrite;

    protected override void OnEditStateChanged() => OnPropertyChanged(nameof(CanEdit));

    /// <summary>Shows the task. With keepTyped, for the same task, a typed date that is not saved stays.</summary>
    public void Show(StationTask? task, bool keepTyped)
    {
        var keep = keepTyped && Task is { } shown && task?.TaskId == shown.TaskId && Date.Trim() != Format.DateText(shown.ScheduleDate);
        if (task?.TaskId != Task?.TaskId) Message = null;
        Showing = true;
        Task = task;
        if (!keep) Date = Format.DateText(task?.ScheduleDate);
        Showing = false;
    }

    /// <summary>OP-SCHED-02 with the version that the screen read. Nothing happens when the date did not change.</summary>
    [RelayCommand]
    public System.Threading.Tasks.Task SaveAsync() => RunSaveAsync(
        () => Task is { } task && Date.Trim() != Format.DateText(task.ScheduleDate),
        async client =>
        {
            var task = Task!;
            if (!TryDate(Date, out var date)) return null;
            var saved = await client.SetTaskScheduleAsync(task.TaskId, new TaskScheduleEdit(task.Version, date));
            Show(saved, keepTyped: false);
            return $"Job {saved.JobId}, {saved.ProductId}: {saved.ProcessId} " +
                   (saved.ScheduleDate is { } day ? $"on {Format.DateText(day)}." : "has no date.");
        });
}
