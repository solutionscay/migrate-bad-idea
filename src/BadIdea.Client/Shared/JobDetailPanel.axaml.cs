using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace BadIdea.Client.Shared;

public partial class JobDetailPanel : UserControl
{
    public JobDetailPanel()
    {
        InitializeComponent();
        // The due date saves when the person leaves it or presses Enter (as a FileMaker field commits); a list saves at once.
        DueDateBox.LostFocus += (_, _) => Save();
        DueDateBox.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            Save();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }

    private void Save()
    {
        if (DataContext is JobHeaderEditor editor) _ = editor.SaveAsync();
    }
}
