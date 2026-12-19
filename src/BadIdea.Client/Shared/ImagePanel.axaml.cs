using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace BadIdea.Client.Shared;

public partial class ImagePanel : UserControl
{
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<ImagePanel, string?>(nameof(Title));
    public static readonly StyledProperty<IImage?> SourceProperty = AvaloniaProperty.Register<ImagePanel, IImage?>(nameof(Source));

    public ImagePanel() => InitializeComponent();

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public IImage? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }
}
