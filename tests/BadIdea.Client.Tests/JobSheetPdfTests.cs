using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using BadIdea.Client.Printing;
using BadIdea.Contracts;

namespace BadIdea.Client.Tests;

/// <summary>
/// The job sheet as a PDF (UI-11, OP-SYS-01): its pages, its rows and the program that opens it. No test opens a real
/// program or sends anything to a printer: the tests replace the opener, and the PDF files go to a temporary folder.
/// </summary>
public sealed class JobSheetPdfTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("badidea-sheets-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>
    /// Done-when of #12: job 1006 prints on one page with the part, the four lines, the tasks and the image (layout 162).
    /// </summary>
    [Fact]
    public Task Job_1006_prints_on_one_page_with_the_part_the_four_lines_the_tasks_and_the_image() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        await using var client = new ShopClient(server.Address);
        foreach (var paper in new[] { Paper.Letter, Paper.A4 })
        {
            var opened = new List<string>();
            var printer = Printer(opened, paper);
            var result = await printer.PrintAsync(client, 1006);

            Assert.False(result.Refusal, result.Text);
            Assert.Equal([result.Path!], opened); // one request, one file, opened one time
            Assert.Contains(result.Path!, result.Text);
            var document = printer.LastDocument!;
            var sheet = printer.LastSheet!;
            Assert.Single(document.Pages);
            Assert.Equal(1, PdfPages(result.Path!));
            Assert.Equal(PaperSize.Of(paper), (document.Width, document.Height));

            var page = document.Pages[0];
            var texts = page.Texts.ToList();
            Assert.Equal("BRENT: Test Part for Brent", texts[0]);
            Assert.Single(page.Items.OfType<SheetImage>());
            Assert.Equal(["BRENT", "BRENT2", "KC0012", "KC0016"], sheet.Lines.Select(l => l.ProductId));
            Assert.Equal(4, page.Rows.Count(r => r.Table == "Items on Order"));
            Assert.Equal(sheet.Tasks.Count, page.Rows.Count(r => r.Table == "Task Detail"));
            Assert.True(sheet.Tasks.Count >= 4, "job 1006 has the tasks of BRENT");
            foreach (var text in new[] { "Job Detail", "Items on Order", "Task Detail", "Job ID", "1006", "Customer", sheet.Customer!,
                         "Job Description", "Status", sheet.JobStatusId!, "Priority", "Shipping", "Quantity", "Due Date", "Start Date",
                         "Qty", "Product ID", "Product Description", "Shipped", "Task", "Task Status", "Schedule Date", "Page 1 of 1" })
                Assert.Contains(text, texts);
            foreach (var task in sheet.Tasks) Assert.Contains(task.ProcessId, texts);
            AssertInside(document);
        }
    });

    /// <summary>Gate of #12: a job with many lines goes on to a second page, and no row is cut.</summary>
    [Fact]
    public Task A_job_with_many_lines_goes_on_to_the_next_page_and_no_row_is_cut() => UiSession.RunAsync(() =>
    {
        var lines = Enumerable.Range(1, 70).Select(i => new JobLine(i, $"PART-{i:000}",
            i % 7 == 0 ? $"A long description of part {i} that does not fit in its column and needs two or three lines on the sheet" : $"Part {i}",
            0)).ToList();
        var tasks = Enumerable.Range(1, 30).Select(i => new JobSheetTask("PART-001", $"Step {i}", TaskStates.Waiting, new DateOnly(2026, 12, 1).AddDays(i))).ToList();
        var sheet = new JobSheet(2001, JobStates.InProgress, "Customer", "Many lines", "FedEx", 1, null, null, 70, "PART-001", "Part 1", 1,
            lines, tasks);
        foreach (var paper in new[] { Paper.Letter, Paper.A4 })
        {
            var document = JobSheetLayout.Build(sheet, paper, DateTime.Now, hasImage: true, JobSheetPdf.Measure);
            Assert.True(document.Pages.Count >= 3, $"{paper}: {document.Pages.Count} pages");
            AssertInside(document);
            // Each row once, in its order; a row with a long text is higher, and still on one page.
            foreach (var (table, count) in new[] { ("Items on Order", 70), ("Task Detail", 30) })
                Assert.Equal(Enumerable.Range(0, count), document.Pages.SelectMany(p => p.Rows).Where(r => r.Table == table).Select(r => r.Index));
            var high = document.Pages.SelectMany(p => p.Rows).Single(r => r is { Table: "Items on Order", Index: 6 });
            Assert.True(high.Bottom - high.Top > 20, "the long description has more than one line");
            // A page that goes on with a table names it again, with its columns.
            foreach (var page in document.Pages.Skip(1).Where(p => p.Rows.Count > 0 && p.Rows[0].Index > 0))
            {
                Assert.Contains($"{page.Rows[0].Table} (continued)", page.Texts);
                Assert.Contains(page.Rows[0].Table == "Task Detail" ? "Task Status" : "Shipped", page.Texts);
            }
            for (var i = 0; i < document.Pages.Count; i++) Assert.Contains($"Page {i + 1} of {document.Pages.Count}", document.Pages[i].Texts);

            var path = Path.Combine(_folder, $"many-{paper}.pdf");
            using (var file = File.Create(path)) JobSheetPdf.Write(document, null, file);
            Assert.Equal(document.Pages.Count, PdfPages(path));
        }
        return Task.CompletedTask;
    });

    /// <summary>
    /// Gate of #12: the PDF opens on Windows, macOS and Linux; when no program opens it, the client tells where the file
    /// is. An unknown job gives a message and no file.
    /// </summary>
    [Fact]
    public Task Without_a_PDF_program_the_message_tells_where_the_file_is() => UiSession.RunAsync(async () =>
    {
        var windows = PdfOpener.StartInfo("/x/sheet.pdf", OSPlatform.Windows);
        Assert.Equal(("/x/sheet.pdf", true), (windows.FileName, windows.UseShellExecute));
        var mac = PdfOpener.StartInfo("/x/sheet.pdf", OSPlatform.OSX);
        Assert.Equal(("open", false, "/x/sheet.pdf"), (mac.FileName, mac.UseShellExecute, mac.ArgumentList.Single()));
        var linux = PdfOpener.StartInfo("/x/sheet.pdf", OSPlatform.Linux);
        Assert.Equal(("xdg-open", false, "/x/sheet.pdf"), (linux.FileName, linux.UseShellExecute, linux.ArgumentList.Single()));
        // No program, a program that ends with an error (as xdg-open without a PDF program), and one that ends well.
        Assert.False(await PdfOpener.OpenAsync(new ProcessStartInfo(Path.Combine(_folder, "no-such-program")) { UseShellExecute = false }));
        if (!OperatingSystem.IsWindows())
        {
            Assert.False(await PdfOpener.OpenAsync(new ProcessStartInfo("false") { UseShellExecute = false }));
            Assert.True(await PdfOpener.OpenAsync(new ProcessStartInfo("true") { UseShellExecute = false }));
        }

        using var server = new TestServer();
        await using var client = new ShopClient(server.Address);
        var printer = new JobSheetPrinter { Folder = _folder, Open = _ => Task.FromResult(false) };
        var result = await printer.PrintAsync(client, 1006);
        Assert.True(result.Refusal);
        Assert.Equal($"No PDF program opened the job sheet of job 1006. The file is here: {result.Path}", result.Text);
        Assert.True(File.Exists(result.Path));
        Assert.StartsWith(_folder, result.Path);

        var missing = await printer.PrintAsync(client, 99999);
        Assert.Equal(new PrintResult("Job 99999 does not exist. There is no job sheet to print.", true), missing);
        Assert.Single(Directory.GetFiles(_folder));
    });

    // ---------------------------------------------------------------------------------------------------------------

    private JobSheetPrinter Printer(List<string> opened, Paper paper) => new()
    {
        Folder = _folder,
        Paper = paper,
        Open = path => { opened.Add(path); return Task.FromResult(true); },
    };

    /// <summary>The number of pages in the page tree of a PDF that Skia wrote (its dictionaries are not compressed).</summary>
    private static int PdfPages(string path)
    {
        var text = Encoding.Latin1.GetString(File.ReadAllBytes(path));
        Assert.StartsWith("%PDF-", text);
        var tree = System.Text.RegularExpressions.Regex.Match(text, @"/Type /Pages\s*/Count (\d+)");
        Assert.True(tree.Success, "the PDF has a page tree");
        return int.Parse(tree.Groups[1].Value);
    }

    /// <summary>Every row is inside the space of its page, above the footer; nothing is outside the paper.</summary>
    private static void AssertInside(SheetDocument document)
    {
        foreach (var (page, i) in document.Pages.Select((p, i) => (p, i)))
        {
            foreach (var row in page.Rows)
                Assert.True(row.Top >= document.Top && row.Bottom <= document.Bottom + 0.01,
                    $"page {i + 1}: row {row.Index} of {row.Table} is at {row.Top:0.0} to {row.Bottom:0.0}; the space is {document.Top} to {document.Bottom:0.0}");
            foreach (var text in page.Items.OfType<SheetText>())
                Assert.True(text.X >= 0 && text.X <= document.Width && text.Y > 0 && text.Y <= document.Height, $"page {i + 1}: \"{text.Text}\" is outside the paper");
            foreach (var image in page.Items.OfType<SheetImage>())
                Assert.True(image.Y + image.Height <= document.Bottom, "the image goes into the footer");
        }
    }
}
