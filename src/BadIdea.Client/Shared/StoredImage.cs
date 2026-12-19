using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BadIdea.Client.Shared;

/// <summary>An image of the server (a stored_file), for an <see cref="ImagePanel"/>. It reads the file only when the id changes.</summary>
public partial class StoredImage : ObservableObject
{
    private long? _fileId;

    [ObservableProperty] public partial Bitmap? Image { get; private set; }

    /// <summary>Shows the file, or nothing when the id is null. The image of an older call does not replace a newer one.</summary>
    public async Task ShowAsync(ShopClient client, long? fileId)
    {
        if (fileId == _fileId) return;
        _fileId = fileId;
        Image = null;
        if (fileId is not { } id) return;
        var image = new Bitmap(new MemoryStream(await client.FileAsync(id)));
        if (_fileId == id) Image = image;
    }

    public void Clear()
    {
        _fileId = null;
        Image = null;
    }
}
