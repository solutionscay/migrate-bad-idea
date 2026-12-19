using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace BadIdea.Client.Shared;

/// <summary>
/// A text box whose value saves when the person leaves it or presses Enter, as a FileMaker field commits. The command
/// runs then; it does nothing when the value did not change.
/// </summary>
public static class CommitBox
{
    public static readonly AttachedProperty<ICommand?> CommandProperty =
        AvaloniaProperty.RegisterAttached<TextBox, ICommand?>("Command", typeof(CommitBox));

    static CommitBox() => CommandProperty.Changed.AddClassHandler<TextBox>((box, e) =>
    {
        if (e.OldValue is not null) return; // the handlers are there
        box.LostFocus += (_, _) => Run(box);
        box.AddHandler(InputElement.KeyDownEvent, (_, key) =>
        {
            if (key.Key != Key.Enter) return;
            Run(box);
            key.Handled = true;
        }, RoutingStrategies.Tunnel);
    });

    public static ICommand? GetCommand(TextBox box) => box.GetValue(CommandProperty);
    public static void SetCommand(TextBox box, ICommand? value) => box.SetValue(CommandProperty, value);

    private static void Run(TextBox box)
    {
        if (GetCommand(box) is { } command && command.CanExecute(null)) command.Execute(null);
    }
}
