using System.Security.Cryptography;
using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;

namespace BadIdea.Server.CutSheets;

/// <summary>
/// POST /files (A#89, OD-05-10): one image, through the server, into stored_file (D-10: the bytes stay in SQLite).
/// Only PNG and JPEG, because the image panels cannot show a PDF. The first bytes of the file decide the type, not
/// its name or the type that the client sends. Part Entry (#4, #5) uses the same upload.
/// </summary>
public static class FileUpload
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF];

    public static void MapFileUpload(this RouteGroupBuilder api) =>
        api.MapPost("/files", UploadAsync)
            // Larger than the limit, so that a file a little too large gets file_too_large and not a broken connection.
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(UploadLimits.MaxBytes * 2));

    private static async Task<IResult> UploadAsync(HttpRequest request, ShopDb db, ILogger<StoredFile> log)
    {
        if (!request.HasFormContentType) throw Refusals.BadRequest("Send the image as a form with one file.");
        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync();
        }
        catch (BadHttpRequestException e) when (e.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            throw TooLarge();
        }
        var file = form.Files.GetFile(UploadLimits.FormField) ?? throw Refusals.BadRequest("Send the image as a form with one file.");
        if (file.Length > UploadLimits.MaxBytes) throw TooLarge();

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer);
        var bytes = buffer.ToArray();
        var type = bytes.AsSpan().StartsWith(Png) ? "image/png" : bytes.AsSpan().StartsWith(Jpeg) ? "image/jpeg" : null;
        if (type is null)
            throw new RefusedException(StatusCodes.Status415UnsupportedMediaType, UploadErrorCodes.UnsupportedType,
                "This file is not a PNG or JPEG image. Choose a PNG or JPEG image.");

        var name = Path.GetFileName(file.FileName);
        var stored = new StoredFile
        {
            Filename = string.IsNullOrWhiteSpace(name) ? "image" : name,
            ContentType = type,
            SizeBytes = bytes.Length,
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
            Content = bytes,
        };
        db.Add(stored);
        await db.SaveChangesAsync();
        log.LogInformation("File {FileId} uploaded: {Type}, {Size} bytes.", stored.Id, type, stored.SizeBytes);
        return Results.Created($"{ApiRoutes.Base}/files/{stored.Id}",
            new StoredFileInfo(stored.Id, stored.Filename, stored.ContentType, stored.SizeBytes, stored.Sha256));
    }

    private static RefusedException TooLarge() => new(StatusCodes.Status413PayloadTooLarge, UploadErrorCodes.FileTooLarge,
        $"The image is larger than {UploadLimits.MaxBytes / 1024 / 1024} MB. Choose a smaller image.");
}
