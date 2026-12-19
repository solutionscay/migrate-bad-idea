using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;

namespace BadIdea.Client.Shared;

/// <summary>
/// The block at the left of a list screen, as on the FileMaker layouts: the title of the screen, "Task Complete",
/// Reset, and the filter fields of the screen. The content is a Grid with the columns "Auto,*" and one row for each
/// field; the rows share the height with the "Task Complete" row, up to the resource FilterRowMaxHeight each, so in a
/// large window the fields stay together at the top. The look is in Styles/Shared.axaml.
/// </summary>
public class FilterBlock : ContentControl
{
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<FilterBlock, string?>(nameof(Title));

    public static readonly StyledProperty<bool> ShowCompletedProperty =
        AvaloniaProperty.Register<FilterBlock, bool>(nameof(ShowCompleted), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<string> CompletedTextProperty =
        AvaloniaProperty.Register<FilterBlock, string>(nameof(CompletedText), "Task Complete");

    public static readonly StyledProperty<ICommand?> ResetCommandProperty =
        AvaloniaProperty.Register<FilterBlock, ICommand?>(nameof(ResetCommand));

    private Grid? _grid;

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>"Task Complete": the list shows the completed records instead of the open ones.</summary>
    public bool ShowCompleted
    {
        get => GetValue(ShowCompletedProperty);
        set => SetValue(ShowCompletedProperty, value);
    }

    public string CompletedText
    {
        get => GetValue(CompletedTextProperty);
        set => SetValue(CompletedTextProperty, value);
    }

    public ICommand? ResetCommand
    {
        get => GetValue(ResetCommandProperty);
        set => SetValue(ResetCommandProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _grid = e.NameScope.Find<Grid>("PART_Rows");
        ShareHeight();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ContentProperty) ShareHeight();
    }

    /// <summary>Each field row gets the same height as the "Task Complete" row, and no row is higher than FilterRowMaxHeight.</summary>
    private void ShareHeight()
    {
        if (_grid is null || _grid.RowDefinitions.Count < 3) return;
        var rows = Math.Max((Content as Grid)?.RowDefinitions.Count ?? 1, 1);
        _grid.RowDefinitions[2].Height = new GridLength(rows, GridUnitType.Star);
        _grid.RowDefinitions[1].Bind(RowDefinition.MaxHeightProperty, this.GetResourceObservable("FilterRowMaxHeight"));
        _grid.RowDefinitions[2].Bind(RowDefinition.MaxHeightProperty, this.GetResourceObservable("FilterRowMaxHeight", v => (double)v! * rows));
    }
}
