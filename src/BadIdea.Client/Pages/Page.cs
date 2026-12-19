using CommunityToolkit.Mvvm.ComponentModel;

namespace BadIdea.Client.Pages;

/// <summary>
/// The navigation keys of the screens. Each button of the navigation bar has one. A key that has a page in
/// <see cref="MainViewModel"/> enables its button.
/// </summary>
public static class PageKeys
{
    public const string Settings = "settings";
    public const string MasterJobQueue = "master-job-queue";
    public const string JobEntry = "job-entry";
    public const string CutSheetEntry = "cut-sheet-entry";
    public const string PartEntry = "part-entry";
    public const string LaserQueue = "queue/laser";
    public const string LaserScheduling = "scheduling/laser";

    /// <summary>A station queue: "queue/brake", "queue/weld" and so on.</summary>
    public static string Queue(string station) => "queue/" + station;

    /// <summary>A station scheduling screen: "scheduling/brake" and so on.</summary>
    public static string Scheduling(string station) => "scheduling/" + station;
}

/// <summary>
/// The view model of a screen. The frame keeps it while the application runs, so a page that a person comes back to
/// has its filter and its selection. A view for the page is a DataTemplate in App.axaml.
/// </summary>
public abstract class Page(MainViewModel shell, string key) : ObservableObject
{
    public MainViewModel Shell => shell;
    public string Key => key;

    /// <summary>The name of the screen, also in the window title.</summary>
    public abstract string Title { get; }

    /// <summary>The lists that the page shows (see ChangeScopes). A change event that names one makes the page read again.</summary>
    public virtual IReadOnlySet<string> Scopes { get; } = new HashSet<string>();

    /// <summary>The page became the current page.</summary>
    public virtual void OnShown() { }

    /// <summary>Reads the data again: after a connection, after a lost connection is back, and after a change event.</summary>
    public virtual Task RefreshAsync(ShopClient client) => Task.CompletedTask;

    /// <summary>The client goes to a different server: the data of the old server must go.</summary>
    public virtual void OnServerChanged() { }
}
