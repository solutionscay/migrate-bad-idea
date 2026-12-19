using BadIdea.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client.Printing;

/// <summary>
/// BR-SYS-02, D-13: after a Complete in this client, one question "Print the job sheet of job n?", for the job of the
/// offer in the answer of the server. Yes prints one time; No closes the question. Only the screen that sent the
/// Complete asks: another client gets only the change event.
/// </summary>
public partial class SheetQuestion(MainViewModel shell, Action<string, bool> show) : ObservableObject
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsAsking), nameof(Text))]
    public partial PrintOffer? Offer { get; set; }

    public bool IsAsking => Offer is not null;

    public string? Text => Offer is { } offer ? $"Print the job sheet of job {offer.JobId}?" : null;

    /// <summary>The question closes first, so a second click cannot print again.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task PrintAsync()
    {
        if (Offer is not { } offer) return Task.CompletedTask;
        Offer = null;
        return shell.Printer.PrintAsync(shell.Client, offer.JobId, show);
    }

    [RelayCommand] private void Decline() => Offer = null;
}
