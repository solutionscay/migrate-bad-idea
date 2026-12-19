using Avalonia.Platform;
using SkiaSharp;

namespace BadIdea.Client.Printing;

/// <summary>
/// Writes the pages of a job sheet as a PDF with Skia, which the client already uses to draw. The fonts are the Inter
/// fonts of the client; the PDF contains them, so it looks the same on each system.
/// </summary>
public static class JobSheetPdf
{
    private static readonly Lazy<SKTypeface> Regular = new(() => Load("Inter-Regular.ttf"));
    private static readonly Lazy<SKTypeface> SemiBold = new(() => Load("Inter-SemiBold.ttf"));
    private static readonly Lazy<SKTypeface> Bold = new(() => Load("Inter-Bold.ttf"));

    private static SKTypeface Load(string file)
    {
        try
        {
            using var stream = AssetLoader.Open(new Uri($"avares://Avalonia.Fonts.Inter/Assets/{file}"));
            return SKTypeface.FromStream(stream) ?? SKTypeface.Default;
        }
        catch (Exception e) when (e is FileNotFoundException or InvalidOperationException)
        {
            return SKTypeface.Default;
        }
    }

    public static SKFont Font(SheetFont kind) => kind switch
    {
        SheetFont.Heading => new SKFont(Bold.Value, 16),
        SheetFont.Title => new SKFont(SemiBold.Value, 11),
        SheetFont.Header => new SKFont(SemiBold.Value, 8.5f),
        SheetFont.Label => new SKFont(Regular.Value, 8.5f),
        SheetFont.Small => new SKFont(Regular.Value, 7.5f),
        _ => new SKFont(Regular.Value, 9.5f),
    };

    private static SKColor Color(SheetFont kind) => kind switch
    {
        SheetFont.Heading or SheetFont.Title => new SKColor(0x2F, 0x48, 0x58),
        SheetFont.Label or SheetFont.Header => new SKColor(0x4A, 0x55, 0x60),
        SheetFont.Small => new SKColor(0x6B, 0x73, 0x7B),
        _ => SKColors.Black,
    };

    /// <summary>The width of a text in points, for the layout.</summary>
    public static float Measure(string text, SheetFont kind)
    {
        using var font = Font(kind);
        return font.MeasureText(text);
    }

    /// <param name="image">The image file of the part (PNG or JPEG), or null.</param>
    public static void Write(SheetDocument document, byte[]? image, Stream output)
    {
        using var picture = image is null ? null : SKImage.FromEncodedData(image);
        var metadata = new SKDocumentPdfMetadata
        {
            Title = $"Job sheet of job {document.JobId}",
            Creator = "Bad Idea",
            Producer = "Bad Idea",
            RasterDpi = 300,
        };
        using var pdf = SKDocument.CreatePdf(output, metadata);
        using var band = new SKPaint { Color = new SKColor(0xEE, 0xF1, 0xF4), Style = SKPaintStyle.Fill };
        using var rule = new SKPaint { Color = new SKColor(0x9A, 0xA4, 0xAE), StrokeWidth = 0.75f, IsAntialias = true };
        foreach (var page in document.Pages)
        {
            var canvas = pdf.BeginPage(document.Width, document.Height);
            foreach (var item in page.Items)
            {
                switch (item)
                {
                    case SheetBand b:
                        canvas.DrawRect(b.X, b.Y, b.Width, b.Height, band);
                        break;
                    case SheetRule r:
                        canvas.DrawLine(r.X1, r.Y, r.X2, r.Y, rule);
                        break;
                    case SheetImage box when picture is not null:
                        var scale = Math.Min(box.Width / picture.Width, box.Height / picture.Height);
                        var (w, h) = (picture.Width * scale, picture.Height * scale);
                        var target = SKRect.Create(box.X + (box.Width - w) / 2, box.Y, w, h);
                        canvas.DrawImage(picture, target, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                        break;
                    case SheetText t:
                        using (var font = Font(t.Font))
                        using (var paint = new SKPaint { Color = Color(t.Font), IsAntialias = true })
                            canvas.DrawText(t.Text, t.X, t.Y, t.AlignRight ? SKTextAlign.Right : SKTextAlign.Left, font, paint);
                        break;
                }
            }
            pdf.EndPage();
        }
        pdf.Close();
    }
}
