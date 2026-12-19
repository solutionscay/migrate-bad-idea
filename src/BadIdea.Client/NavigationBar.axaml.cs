using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.LogicalTree;

namespace BadIdea.Client;

public partial class NavigationBar : UserControl
{
    private MainViewModel? _model;

    public NavigationBar() => InitializeComponent();

    /// <summary>The buttons that open a page, with their keys.</summary>
    public IEnumerable<Button> PageButtons =>
        Buttons.GetLogicalDescendants().OfType<Button>().Append(SettingsButton).Where(b => b.CommandParameter is string);

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_model is not null) _model.PropertyChanged -= OnModelChanged;
        _model = DataContext as MainViewModel;
        if (_model is not null) _model.PropertyChanged += OnModelChanged;
        MarkCurrent();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.CurrentPageKey)) MarkCurrent();
    }

    /// <summary>The button of the current page has the class "current".</summary>
    private void MarkCurrent()
    {
        foreach (var button in PageButtons)
            button.Classes.Set("current", button.CommandParameter as string == _model?.CurrentPageKey);
    }
}
