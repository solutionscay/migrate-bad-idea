using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace BadIdea.Client.Pages;

/// <summary>
/// Shows the current page. The view of a page is made once, from its DataTemplate, and kept: when a person comes
/// back, the page has the same view, with its scroll position, its selection and its typed text. Only the current
/// view is visible.
/// </summary>
public class PageHost : Panel
{
    public static readonly StyledProperty<Page?> PageProperty = AvaloniaProperty.Register<PageHost, Page?>(nameof(Page));

    private readonly Dictionary<Page, Control> _views = [];

    public Page? Page
    {
        get => GetValue(PageProperty);
        set => SetValue(PageProperty, value);
    }

    /// <summary>The view of the current page.</summary>
    public Control? CurrentView => Page is { } page ? _views.GetValueOrDefault(page) : null;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != PageProperty || Page is not { } page) return;
        if (!_views.ContainsKey(page))
        {
            var view = this.FindDataTemplate(page)?.Build(page)
                ?? new TextBlock { Text = $"The page {page.Title} has no view." };
            view.DataContext = page;
            _views[page] = view;
            Children.Add(view);
        }
        foreach (var (owner, view) in _views) view.IsVisible = owner == page;
    }
}
