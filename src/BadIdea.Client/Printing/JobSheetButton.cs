using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client.Printing;

/// <summary>
/// "Print job sheet" of a screen (UI-01, and Job Detail of UI-07 and UI-08). It prints the job that the screen shows,
/// with the data of the server at the moment of the click. The result goes to the message line of the screen.
/// </summary>
public partial class JobSheetButton : ObservableObject
{
    private readonly MainViewModel _shell;
    private readonly Action<string, bool> _show;

    /// <param name="show">Shows the result: the text, and true for a refusal.</param>
    public JobSheetButton(MainViewModel shell, Action<string, bool> show)
    {
        (_shell, _show) = (shell, show);
        shell.PropertyChanged += OnShellChanged;
    }

    /// <summary>The job of the screen, or null.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanPrint))]
    public partial int? JobId { get; set; }

    /// <summary>The button stays enabled while a sheet is made, so it keeps the focus; a second click waits for nothing.</summary>
    public bool CanPrint => JobId is not null && _shell.IsConnected;

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task PrintAsync() => JobId is { } jobId ? _shell.Printer.PrintAsync(_shell.Client, jobId, _show) : Task.CompletedTask;

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsConnected)) OnPropertyChanged(nameof(CanPrint));
    }
}
