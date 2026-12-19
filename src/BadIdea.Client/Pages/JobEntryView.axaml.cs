using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace BadIdea.Client.Pages;

public partial class JobEntryView : UserControl
{
    private JobEntryPage? _page;

    public JobEntryView()
    {
        InitializeComponent();
        // A text box of the job saves when the person leaves it or presses Enter (as a FileMaker field commits).
        AddHandler(LostFocusEvent, (_, e) => SaveFrom(e.Source), RoutingStrategies.Bubble);
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && SaveFrom(e.Source)) e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_page is not null) _page.FocusRequested -= OnFocusRequested;
        _page = DataContext as JobEntryPage;
        if (_page is not null) _page.FocusRequested += OnFocusRequested;
    }

    private bool SaveFrom(object? source)
    {
        if (source is not TextBox { Classes: var classes } || !classes.Contains("saves") || _page is null) return false;
        _ = _page.SaveAsync();
        return true;
    }

    private void OnFocusRequested(string target)
    {
        Control box = target == "customer" ? CustomerBox : CutSheetBox;
        // Later, because the box can be disabled until the page shows the new job.
        Dispatcher.UIThread.Post(() => box.Focus(), DispatcherPriority.Input);
    }
}
