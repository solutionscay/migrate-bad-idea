using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using BadIdea.Client.Pages;
using BadIdea.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BadIdea.Client.Shared;

/// <summary>
/// The Job Detail panel of a queue screen (UI-07): the job, and the edits of its header. Status is the status list of
/// the screen (OP-JOB-04, with Cancel from #7). Shipping, Priority and Due Date save at once through OP-JOB-02 with the
/// version of the job that the screen shows. After a refusal, a value that the person chose or typed stays in its
/// field, and the screen reads the job again.
/// </summary>
public partial class JobHeaderEditor : ObservableObject
{
    private readonly MainViewModel _shell;
    private readonly SemaphoreSlim _saveLock = new(1);
    private bool _showing; // the fields change because a job is shown, not because the person changed them

    public JobHeaderEditor(MainViewModel shell, string screen)
    {
        _shell = shell;
        Status = new JobStatusEditor(shell, screen);
        Status.Done += _ => ChangedAsync();
        Status.Message += Show;
        Status.Refused += ChangedAsync;
        Status.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(JobStatusEditor.IsAskingCancel) && Status.IsAskingCancel) Message = null; // the question takes its place
        };
        shell.PropertyChanged += OnShellChanged;
        Sheet = new Printing.JobSheetButton(shell, Show);
    }

    public JobStatusEditor Status { get; }

    /// <summary>"Print job sheet" (UI-11, OP-SYS-01) of the job of the panel. Its result shows under the fields.</summary>
    public Printing.JobSheetButton Sheet { get; }

    /// <summary>The result of the last edit, under the fields of the panel. It stays when the job leaves the list (a cancel).</summary>
    [ObservableProperty] public partial string? Message { get; set; }
    [ObservableProperty] public partial bool IsMessageRefusal { get; set; }

    /// <summary>An edit was saved or refused: the screen reads the job again.</summary>
    public event Func<Task>? Changed;

    public ObservableCollection<string> ShippingChoices { get; } = [];
    public ObservableCollection<int> PriorityChoices { get; } = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanEdit))]
    public partial JobDetail? Job { get; private set; }

    [ObservableProperty] public partial string? ShippingId { get; set; }
    [ObservableProperty] public partial int? Priority { get; set; }
    [ObservableProperty] public partial string DueDate { get; set; } = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanEdit))]
    public partial bool IsWorking { get; private set; }

    /// <summary>The fields are enabled only when the server permits the edit (allowed_actions).</summary>
    public bool CanEdit => Job?.AllowedActions.Contains(JobActions.Update) == true && _shell.IsConnected && !IsWorking;

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsConnected)) OnPropertyChanged(nameof(CanEdit));
    }

    /// <summary>The values of the lists, once for each server. The screen calls it before it shows a job.</summary>
    public async Task LoadChoicesAsync(ShopClient client)
    {
        if (ShippingChoices.Count == 0)
        {
            var choices = await client.JobEntryChoicesAsync();
            foreach (var shipping in choices.Shipping) ShippingChoices.Add(shipping);
            foreach (var priority in choices.Priorities) PriorityChoices.Add(priority);
        }
        if (Status.Choices.Count == 0) await Status.LoadChoicesAsync(client);
    }

    public void OnServerChanged()
    {
        Show(null, keepTyped: false);
        Message = null;
        ShippingChoices.Clear();
        PriorityChoices.Clear();
        Status.OnServerChanged();
    }

    /// <summary>
    /// Shows the job. With keepTyped, for the same job, a field whose value the person changed and that is not saved
    /// keeps that value; the other fields show the new values.
    /// </summary>
    public void Show(JobDetail? job, bool keepTyped)
    {
        var typed = keepTyped && Job is { } shown && job?.JobId == shown.JobId ? ChangedFields(shown) : [];
        if (job is not null && job.JobId != Job?.JobId) Message = null;
        _showing = true;
        Job = job;
        Sheet.JobId = job?.JobId;
        // A list must contain the value of the job, or it would clear the selection (and that would save).
        if (job?.ShippingId is { } shipping && !ShippingChoices.Contains(shipping)) ShippingChoices.Add(shipping);
        if (job?.Priority is { } priority && !PriorityChoices.Contains(priority)) PriorityChoices.Add(priority);
        if (!typed.Contains(nameof(ShippingId))) ShippingId = job?.ShippingId;
        if (!typed.Contains(nameof(Priority))) Priority = job?.Priority;
        if (!typed.Contains(nameof(DueDate))) DueDate = Format.DateText(job?.DueDate);
        _showing = false;
        Status.Show(job?.JobId, job?.Version ?? 0, job?.JobStatusId, job?.AllowedActions ?? []);
    }

    private HashSet<string> ChangedFields(JobDetail job)
    {
        var changed = new HashSet<string>();
        if (ShippingId != job.ShippingId) changed.Add(nameof(ShippingId));
        if (Priority != job.Priority) changed.Add(nameof(Priority));
        if (DueDate.Trim() != Format.DateText(job.DueDate)) changed.Add(nameof(DueDate));
        return changed;
    }

    /// <summary>
    /// OP-JOB-02: saves Shipping, Priority and Due Date with the version that the screen read. The other fields of the
    /// job go with their shown values. Nothing happens when no field changed. A list calls it when its value changes;
    /// the panel calls it when the due date loses the focus or gets Enter.
    /// </summary>
    public async Task SaveAsync()
    {
        await _saveLock.WaitAsync();
        try
        {
            if (_shell.Client is not { } client || Job is not { } job || ChangedFields(job).Count == 0) return;
            DateOnly? dueDate = null;
            if (DueDate.Trim() != "")
            {
                if (!DateOnly.TryParse(DueDate.Trim(), CultureInfo.CurrentCulture, out var date))
                {
                    Show($"The due date must be a date, for example {Format.DateText(DateOnly.FromDateTime(DateTime.Today.AddDays(14)))}.", true);
                    return;
                }
                dueDate = date;
            }
            IsWorking = true;
            try
            {
                var saved = await client.UpdateJobAsync(job.JobId, new JobFields
                {
                    Version = job.Version, Customer = job.Customer, Description = job.Description,
                    ShippingId = ShippingId, Priority = Priority, DueDate = dueDate,
                    ProductId = job.ProductId, QuantityOrdered = job.QuantityOrdered, CutSheetId = job.CutSheetId, LaserId = job.LaserId,
                });
                // The saved values and the new version show before the lock opens (#24). Enter saves, the box is
                // disabled while it saves and loses the focus, and that save waits here: it must find nothing changed,
                // not send the old version. The screen reads the whole job again after this.
                if (Job?.JobId == saved.JobId)
                    Show(job with { Version = saved.Version, ShippingId = saved.ShippingId, Priority = saved.Priority, DueDate = saved.DueDate }, keepTyped: false);
                Show($"Job {job.JobId} is saved.", false);
            }
            catch (JobRefusedException e)
            {
                Show(e.Message, true);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
            {
                Show($"No answer from the server: {e.Message}", true);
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
        await ChangedAsync();
    }

    private void Show(string text, bool refusal)
    {
        IsMessageRefusal = refusal;
        Message = text;
    }

    private Task ChangedAsync() => Changed?.Invoke() ?? Task.CompletedTask;

    // A list saves when its value changes. The due date saves when the panel calls SaveAsync.
    partial void OnShippingIdChanged(string? value) => SaveSelection();
    partial void OnPriorityChanged(int? value) => SaveSelection();

    private void SaveSelection()
    {
        if (!_showing) _ = SaveAsync();
    }
}
