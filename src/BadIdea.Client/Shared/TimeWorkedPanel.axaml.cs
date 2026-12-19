using Avalonia.Controls;

namespace BadIdea.Client.Shared;

/// <summary>The Time Worked list with "Edit Time Worked" (see the .axaml file). The DataContext is a <see cref="TimeEditor"/>.</summary>
public partial class TimeWorkedPanel : UserControl
{
    public TimeWorkedPanel() => InitializeComponent();
}
