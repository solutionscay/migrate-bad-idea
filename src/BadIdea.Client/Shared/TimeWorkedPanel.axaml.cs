using System.Collections;
using Avalonia;
using Avalonia.Controls;

namespace BadIdea.Client.Shared;

/// <summary>The Time Worked list (see the .axaml file). Entries: the laser runs or the time entries of a task.</summary>
public partial class TimeWorkedPanel : UserControl
{
    public static readonly StyledProperty<IEnumerable?> EntriesProperty =
        AvaloniaProperty.Register<TimeWorkedPanel, IEnumerable?>(nameof(Entries));

    public TimeWorkedPanel() => InitializeComponent();

    public IEnumerable? Entries
    {
        get => GetValue(EntriesProperty);
        set => SetValue(EntriesProperty, value);
    }
}
