using Avalonia.Controls;
using Avalonia.Platform.Storage;
using BadIdea.Contracts;

namespace BadIdea.Client.Shared;

/// <summary>An image that the person chose, for the upload.</summary>
public record PickedImage(string Name, byte[] Content);

/// <summary>Lets the person choose an image file. A page gets one from its view; a test can give its own.</summary>
public interface IImagePicker
{
    /// <returns>Null when the person closes the dialog without a file.</returns>
    Task<PickedImage?> PickAsync();
}

/// <summary>The file dialog of the system, for PNG and JPEG images (the types that the server accepts).</summary>
public class SystemImagePicker(TopLevel window) : IImagePicker
{
    public static FilePickerOpenOptions Options { get; } = new()
    {
        Title = "Choose an image",
        AllowMultiple = false,
        FileTypeFilter =
        [
            new FilePickerFileType("PNG or JPEG image")
            {
                Patterns = ["*.png", "*.jpg", "*.jpeg"],
                MimeTypes = ["image/png", "image/jpeg"],
                AppleUniformTypeIdentifiers = ["public.png", "public.jpeg"],
            },
        ],
    };

    public async Task<PickedImage?> PickAsync()
    {
        var files = await window.StorageProvider.OpenFilePickerAsync(Options);
        if (files.Count == 0) return null;
        await using var stream = await files[0].OpenReadAsync();
        return new PickedImage(files[0].Name, await ReadAsync(stream));
    }

    /// <summary>
    /// Reads at most one byte more than the server accepts: a larger file then reaches the server as too large, and
    /// the person gets its message, without a large file in memory.
    /// </summary>
    public static async Task<byte[]> ReadAsync(Stream stream)
    {
        var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while (buffer.Length <= UploadLimits.MaxBytes
               && (read = await stream.ReadAsync(chunk.AsMemory(0, (int)Math.Min(chunk.Length, UploadLimits.MaxBytes + 1 - buffer.Length)))) > 0)
            buffer.Write(chunk, 0, read);
        return buffer.ToArray();
    }
}
