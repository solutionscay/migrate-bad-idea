using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client.Pages;

/// <summary>
/// The server address. ServerAddress is the typed text; it becomes the saved address only with Connect.
/// The connection state is on <see cref="Page.Shell"/>.
/// </summary>
public partial class SettingsPage(MainViewModel shell) : Page(shell, PageKeys.Settings)
{
    public override string Title => "Settings";

    [ObservableProperty] public partial string ServerAddress { get; set; } = shell.Settings.ServerAddress;
    [ObservableProperty] public partial string? AddressResult { get; set; }
    [ObservableProperty] public partial bool IsAddressResultBad { get; set; }

    private int _testRuns;

    /// <summary>Each time Settings opens, it shows the saved address.</summary>
    public override void OnShown()
    {
        ServerAddress = Shell.Settings.ServerAddress;
        AddressResult = null;
    }

    /// <summary>
    /// Tells if the typed address answers. The connection and the saved address do not change. The button stays enabled
    /// while the test runs, so it keeps the focus: Esc and Tab work after the test (#15). Only the result of the last
    /// test for the typed text shows.
    /// </summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task TestAddressAsync()
    {
        if (ReadTypedAddress() is not { } server) return;
        var (typed, run) = (ServerAddress, ++_testRuns);
        ShowAddressResult("Testing...", bad: false);
        var reason = await ShopClient.TestAsync(server);
        if (typed == ServerAddress && run == _testRuns) ShowAddressResult(reason ?? $"The server at {server} answers.", bad: reason is not null);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ConnectAsync()
    {
        if (ReadTypedAddress() is not { } server) return;
        AddressResult = null;
        await Shell.ConnectAsync(server, ServerAddress.Trim());
    }

    [RelayCommand] private void Close() => Shell.CloseSettings();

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
}
