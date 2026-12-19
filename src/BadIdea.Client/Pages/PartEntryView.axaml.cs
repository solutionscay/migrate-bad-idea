using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Threading;
using BadIdea.Client.Shared;

namespace BadIdea.Client.Pages;

public partial class PartEntryView : UserControl
{
    private PartEntryPage? _page;

    /// <summary>The control that had the focus when the dialog opened: it gets the focus back when the dialog closes.</summary>
    private IInputElement? _opener;

    public PartEntryView() => InitializeComponent();

    /// <summary>
    /// The height of an image row of the Weld, Tap and Finishing tabs: about two thirds of the width of the list, so the
    /// images grow with the window and a large screen has no small images in a large empty list.
    /// </summary>
    public static readonly IValueConverter ImageRowHeight =
        new FuncValueConverter<double, double>(width => Math.Clamp((width - 24) * 0.62, 110, 520));

    /// <summary>The page gets the file dialog of the window that shows it, unless a test gave its own.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is PartEntryPage { ImagePicker: null } page && TopLevel.GetTopLevel(this) is { } window)
            page.ImagePicker = new SystemImagePicker(window);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_page is not null) _page.PropertyChanged -= OnPageChanged;
        _page = DataContext as PartEntryPage;
        if (_page is not null) _page.PropertyChanged += OnPageChanged;
    }

    /// <summary>UI-04, UI-05: the focus goes into the dialog when it opens, and back to the opening button when it closes.</summary>
    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PartEntryPage.Dialog) || _page is null) return;
        var focus = TopLevel.GetTopLevel(this)?.FocusManager;
        if (_page.Dialog is { } dialog)
        {
            _opener ??= focus?.GetFocusedElement();
            Dispatcher.UIThread.Post(() => (dialog.IsNewProfile ? DialogFirstField : DialogDescription).Focus(), DispatcherPriority.Loaded);
        }
        else
        {
            var opener = _opener;
            _opener = null;
            Dispatcher.UIThread.Post(() => opener?.Focus(), DispatcherPriority.Loaded);
        }
    }
}
