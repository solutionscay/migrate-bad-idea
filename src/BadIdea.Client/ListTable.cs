using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace BadIdea.Client;

/// <summary>
/// Makes a list with columns fill its width: the columns share the width in proportion to their design widths.
/// The style for ListBox.rows sets it on the list and on the grid of each row. The header is the grid directly above
/// the list in the same parent grid. It has the same columns as the rows, so the two stay aligned. A text of a row that
/// can end with "..." has a tooltip with the full text.
/// </summary>
public static class ListTable
{
    // The design width of a column that is "*" in the XAML.
    private const double WideColumn = 150;

    // The scroll bar lies over the right side of the list. The rows keep this space free (the padding in the style),
    // and the header too.
    private const double ScrollBarSpace = 17;

    public static readonly AttachedProperty<bool> FillWidthProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("FillWidth", typeof(ListTable));

    static ListTable() => FillWidthProperty.Changed.AddClassHandler<Control>((control, e) =>
    {
        if (e.NewValue is not true) return;
        if (control is Grid row)
        {
            ShareWidth(row);
            foreach (var text in row.Children.OfType<TextBlock>().Where(t => t.TextTrimming != TextTrimming.None))
                text.Bind(ToolTip.TipProperty, text.GetObservable(TextBlock.TextProperty));
        }
        else if (control.Parent is Grid table)
        {
            table.MinWidth = 0;
            foreach (var header in table.Children.OfType<Grid>().Where(g => Grid.GetRow(g) == Grid.GetRow(control) - 1))
            {
                header.Margin = new Thickness(header.Margin.Left, header.Margin.Top, ScrollBarSpace + 1, header.Margin.Bottom);
                ShareWidth(header);
            }
        }
    });

    public static bool GetFillWidth(Control control) => control.GetValue(FillWidthProperty);
    public static void SetFillWidth(Control control, bool value) => control.SetValue(FillWidthProperty, value);

    private static void ShareWidth(Grid grid)
    {
        if (!grid.ColumnDefinitions.Any(c => c.Width.IsAbsolute)) return; // done before
        foreach (var column in grid.ColumnDefinitions)
            column.Width = new GridLength(column.Width.Value * (column.Width.IsStar ? WideColumn : 1), GridUnitType.Star);
    }
}
