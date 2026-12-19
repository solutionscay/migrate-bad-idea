using Avalonia;
using Avalonia.Controls;
using BadIdea.Client.Shared;

namespace BadIdea.Client.Pages;

public partial class CutSheetEntryView : UserControl
{
    public CutSheetEntryView() => InitializeComponent();

    /// <summary>The page gets the file dialog of the window that shows it, unless a test gave its own.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is CutSheetEntryPage { ImagePicker: null } page && TopLevel.GetTopLevel(this) is { } window)
            page.ImagePicker = new SystemImagePicker(window);
    }
}
