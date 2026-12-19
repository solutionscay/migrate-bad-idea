using Avalonia.Controls;
using Avalonia.Threading;

namespace BadIdea.Client.Pages;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        PropertyChanged += (_, e) =>
        {
            // Later, because a control that was hidden until now cannot take the focus yet.
            if (e.Property == IsVisibleProperty && IsVisible) Dispatcher.UIThread.Post(() => Address.Focus(), DispatcherPriority.Input);
        };
    }
}
