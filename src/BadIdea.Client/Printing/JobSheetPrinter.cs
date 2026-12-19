using System.Net;
using BadIdea.Contracts;

namespace BadIdea.Client.Printing;

/// <summary>The result of a print request, for the message line of the screen.</summary>
/// <param name="Path">The PDF file, when it was written.</param>
public sealed record PrintResult(string Text, bool Refusal, string? Path = null);

/// <summary>
/// OP-SYS-01 on the client (UI-11): reads the job sheet from the server at the moment of the request (never the data
/// on the screen), makes a PDF file and opens it in the PDF program of the system. One request makes one file and opens
/// it one time. Nothing goes to a printer without the person.
/// </summary>
public sealed class JobSheetPrinter
{
    /// <summary>The folder of the PDF files. The system cleans its temporary folder.</summary>
    public string Folder { get; set; } = Path.Combine(Path.GetTempPath(), "BadIdea", "job-sheets");

    /// <summary>Opens the file; false when no program opened it. A test replaces it.</summary>
    public Func<string, Task<bool>> Open { get; set; } = PdfOpener.OpenAsync;

    public Paper Paper { get; set; } = PaperSize.ForRegion();

    /// <summary>The last sheet that this client made, with its pages.</summary>
    public SheetDocument? LastDocument { get; private set; }

    public JobSheet? LastSheet { get; private set; }

    /// <summary>
    /// A request of a button or of the question after Complete: shows the result. While one sheet is made, a second
    /// request does nothing, so one click makes one file and opens it one time.
    /// </summary>
    public async Task PrintAsync(ShopClient? client, int jobId, Action<string, bool> show)
    {
        if (client is null || _busy) return;
        _busy = true;
        try
        {
            var result = await PrintAsync(client, jobId);
            show(result.Text, result.Refusal);
        }
        finally
        {
            _busy = false;
        }
    }

    private bool _busy;

    public async Task<PrintResult> PrintAsync(ShopClient client, int jobId)
    {
        JobSheet sheet;
        try
        {
            sheet = await client.JobSheetAsync(jobId);
        }
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return new PrintResult($"Job {jobId} does not exist. There is no job sheet to print.", true);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            return new PrintResult($"Cannot read the job sheet of job {jobId}: {e.Message}", true);
        }
        var readAt = DateTime.Now;

        byte[]? image = null;
        if (sheet.ProductImageFileId is { } fileId)
        {
            try
            {
                image = await client.FileAsync(fileId);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
            {
                image = null; // the sheet prints without the image
            }
        }

        var document = JobSheetLayout.Build(sheet, Paper, readAt, image is not null, JobSheetPdf.Measure);
        var path = Path.Combine(Folder, $"job-sheet-{jobId}-{readAt:yyyyMMdd-HHmmss-fff}.pdf");
        try
        {
            Directory.CreateDirectory(Folder);
            await using var file = File.Create(path);
            JobSheetPdf.Write(document, image, file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new PrintResult($"Cannot write the job sheet of job {jobId}: {e.Message}", true);
        }
        (LastSheet, LastDocument) = (sheet, document);

        var pages = document.Pages.Count == 1 ? "1 page" : $"{document.Pages.Count} pages";
        return await Open(path)
            ? new PrintResult($"The job sheet of job {jobId} ({pages}) is open in the PDF program. Print it from there. File: {path}", false, path)
            : new PrintResult($"No PDF program opened the job sheet of job {jobId}. The file is here: {path}", true, path);
    }
}
