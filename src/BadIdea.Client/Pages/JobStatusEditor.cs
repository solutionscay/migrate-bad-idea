using System.Collections.ObjectModel;
using System.ComponentModel;
using BadIdea.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client.Pages;

/// <summary>
/// The status list and "Cancel Job" of a screen (OP-JOB-04, OP-JOB-05). The list has the statuses of the screen
/// (BR-JOB-10). A status from it saves at once. "Canceled", from the list or from the button, asks for a reason and a
/// confirmation first. The editor sends the version of the job that the screen shows; the screen gets the result.
/// </summary>
public partial class JobStatusEditor : ObservableObject
{
    private readonly MainViewModel _shell;
    private readonly string _screen;
    private readonly List<string> _screenStatuses = [];
    private bool _showing; // the selection changes because a job is shown, not because the person changed it
    private int? _jobId;
    private int _version;
    private string? _status;

    public JobStatusEditor(MainViewModel shell, string screen)
    {
        _shell = shell;
        _screen = screen;
        shell.PropertyChanged += OnShellChanged;
    }

    /// <summary>The command worked. The screen shows the job again.</summary>
    public event Func<MasterJobDetail, Task>? Done;

    /// <summary>A text for the message line of the screen: (text, is a refusal).</summary>
    public event Action<string, bool>? Message;

    /// <summary>The server refused the command. The screen reads the job again; the typed reason stays.</summary>
    public event Func<Task>? Refused;

    /// <summary>The statuses of the screen, and the status of the job when it is not one of them (for example "In Progress").</summary>
    public ObservableCollection<string> Choices { get; } = [];

    [ObservableProperty] public partial string? SelectedStatus { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanChange), nameof(ShowCancelButton))]
    public partial IReadOnlyList<string> Allowed { get; private set; } = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowCancelButton))]
    public partial bool IsAskingCancel { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanConfirmCancel))]
    public partial string Reason { get; set; } = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanChange), nameof(CanConfirmCancel))]
    public partial bool IsWorking { get; private set; }

    /// <summary>The list is enabled only when the server permits a status change (allowed_actions).</summary>
    public bool CanChange => Allowed.Contains(JobActions.ChangeStatus) && _shell.IsConnected && !IsWorking;

    /// <summary>The button shows only when the server permits the cancel (allowed_actions).</summary>
    public bool ShowCancelButton => Allowed.Contains(JobActions.Cancel) && !IsAskingCancel;

    public bool CanConfirmCancel => Reason.Trim() != "" && _shell.IsConnected && !IsWorking;

    public string CancelQuestion => $"Cancel job {_jobId}? It leaves all queues, and a time that runs stops. It cannot be undone. Why is it canceled?";

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.IsConnected)) return;
        OnPropertyChanged(nameof(CanChange));
        OnPropertyChanged(nameof(CanConfirmCancel));
    }

    public async Task LoadChoicesAsync(ShopClient client)
    {
        var statuses = await client.JobStatusChoicesAsync(_screen);
        _screenStatuses.Clear();
        _screenStatuses.AddRange(statuses);
        ShowChoices();
    }

    public void OnServerChanged()
    {
        _screenStatuses.Clear();
        Show(null, 0, null, []);
    }

    /// <summary>Shows the status of the job. A question for a cancel stays open, with its reason, while the job can still be canceled.</summary>
    public void Show(int? jobId, int version, string? status, IReadOnlyList<string> allowed)
    {
        if (jobId != _jobId || !allowed.Contains(JobActions.Cancel)) CloseQuestion();
        (_jobId, _version, _status) = (jobId, version, status);
        Allowed = allowed;
        OnPropertyChanged(nameof(CancelQuestion));
        ShowChoices();
    }

    private void ShowChoices()
    {
        _showing = true;
        Choices.Clear();
        if (_status is { } status && !_screenStatuses.Contains(status)) Choices.Add(status);
        foreach (var choice in _screenStatuses) Choices.Add(choice);
        SelectedStatus = IsAskingCancel ? JobStates.Canceled : _status;
        _showing = false;
    }

    partial void OnSelectedStatusChanged(string? value)
    {
        if (_showing || value is null || value == _status || _jobId is null) return;
        if (value == JobStates.Canceled) IsAskingCancel = true; // the same as the button: a reason and a confirmation first
        else _ = ChangeAsync(value);
    }

    [RelayCommand]
    private void AskCancel()
    {
        IsAskingCancel = true;
        ShowChoices();
    }

    [RelayCommand]
    private void KeepJob()
    {
        CloseQuestion();
        ShowChoices();
    }

    private void CloseQuestion()
    {
        IsAskingCancel = false;
        Reason = "";
    }

    /// <summary>OP-JOB-04 with a status that is not "Canceled".</summary>
    private async Task ChangeAsync(string status)
    {
        if (_shell.Client is not { } client || _jobId is not { } jobId) return;
        await RunAsync(async () =>
        {
            var job = await client.ChangeJobStatusAsync(jobId, new StatusCommand(status, _screen, _version));
            Message?.Invoke($"Job {jobId} is now \"{job.JobStatusId}\".", false);
            if (Done is { } done) await done(job);
        });
        ShowChoices(); // after a refusal, the list shows the status of the job again
    }

    /// <summary>OP-JOB-05, after the person typed a reason and said yes.</summary>
    [RelayCommand]
    private async Task ConfirmCancelAsync()
    {
        if (_shell.Client is not { } client || _jobId is not { } jobId || !CanConfirmCancel) return;
        await RunAsync(async () =>
        {
            var job = await client.CancelJobAsync(jobId, new CancelCommand(Reason.Trim(), _version));
            CloseQuestion();
            Message?.Invoke($"Job {jobId} is canceled.", false);
            if (Done is { } done) await done(job);
        });
    }

    private async Task RunAsync(Func<Task> command)
    {
        IsWorking = true;
        try
        {
            await command();
        }
        catch (StatusRefusedException e)
        {
            Message?.Invoke(e.Message, true);
            if (e.Current is { } current && current.JobId == _jobId) Show(current.JobId, current.Version, current.JobStatusId, current.AllowedActions);
            if (Refused is { } refused) await refused();
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Message?.Invoke($"No answer from the server: {e.Message}", true);
        }
        finally
        {
            IsWorking = false;
        }
    }
}
