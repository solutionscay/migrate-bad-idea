using Avalonia;
using Avalonia.Controls;

namespace BadIdea.Client.Pages;

public partial class JobCancelPanel : UserControl
{
    /// <summary>False on a screen where only "Canceled" in the status list asks (the Laser Queue): the panel then shows only the question.</summary>
    public static readonly StyledProperty<bool> ShowsButtonProperty = AvaloniaProperty.Register<JobCancelPanel, bool>(nameof(ShowsButton), true);

    public JobCancelPanel() => InitializeComponent();

    public bool ShowsButton
    {
        get => GetValue(ShowsButtonProperty);
        set => SetValue(ShowsButtonProperty, value);
    }
}
