using Avalonia.Controls;

namespace BadIdea.Client;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // These values replace the ones in MainWindow.axaml. Those lines are next to lines of the record toolbar commit
        // (058d75f): a change there would make a conflict when that commit is reverted. When the toolbar is there to
        // stay, move these values to the XAML.
        var queue = (Grid)QueueFilters.Parent!;
        queue.Height = double.NaN; // PageRows gives the height
        queue.ColumnDefinitions = new("Auto,0,*");
        var details = (Grid)JobPanels.Parent!;
        details.MinHeight = 360;
        details.ColumnDefinitions = [new() { MinWidth = 376 }, new() { MinWidth = 392 }, new()];
    }
}
