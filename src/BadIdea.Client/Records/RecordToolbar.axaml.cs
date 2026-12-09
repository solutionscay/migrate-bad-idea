using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace BadIdea.Client.Records;

/// <summary>
/// A toolbar for a list screen, like the status toolbar of FileMaker. Set DataContext to a <see cref="RecordList"/>.
/// The shortcuts work in the full window while the toolbar is visible.
/// </summary>
public partial class RecordToolbar : UserControl
{
    private TopLevel? _window;

    public RecordToolbar()
    {
        InitializeComponent();
        PositionBox.GotFocus += (_, _) => Dispatcher.UIThread.Post(PositionBox.SelectAll);
        PositionBox.LostFocus += (_, _) => (DataContext as RecordList)?.CancelPositionInputCommand.Execute(null);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this);
        // Tunnel: before a list or a text box uses the key.
        _window?.AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _window?.RemoveHandler(KeyDownEvent, OnWindowKeyDown);
        base.OnDetachedFromVisualTree(e);
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (!IsEffectivelyVisible || DataContext is not RecordList list) return;
        var command = Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control; // Cmd on macOS
        switch (e.Key)
        {
            case Key.Up when e.KeyModifiers == KeyModifiers.Control: Run(list.PreviousCommand); break;
            case Key.Down when e.KeyModifiers == KeyModifiers.Control: Run(list.NextCommand); break;
            case Key.J when e.KeyModifiers == command: Run(list.ShowAllCommand); break;
            case Key.F when e.KeyModifiers == command:
                QuickFindBox.Focus();
                QuickFindBox.SelectAll();
                break;
            default: return;
        }
        e.Handled = true;
    }

    private static void Run(System.Windows.Input.ICommand command)
    {
        if (command.CanExecute(null)) command.Execute(null);
    }
}
