using System.Globalization;
using BadIdea.Contracts;

namespace BadIdea.Client.Printing;

/// <summary>The paper of the sheet, upright. The plan has no paper size (UI-11): Letter or A4.</summary>
public enum Paper { Letter, A4 }

public static class PaperSize
{
    /// <summary>The size in points (1/72 inch).</summary>
    public static (float Width, float Height) Of(Paper paper) => paper == Paper.Letter ? (612f, 792f) : (595.28f, 841.89f);

    /// <summary>Letter where the region does not use metric units (for example the United States), else A4.</summary>
    public static Paper ForRegion() => RegionInfo.CurrentRegion.IsMetric ? Paper.A4 : Paper.Letter;
}

/// <summary>The kinds of text on the sheet. The PDF writer gives each one its font, size and color.</summary>
public enum SheetFont { Heading, Title, Label, Text, Header, Small }

public abstract record SheetItem;

/// <summary>One line of text. Y is the base line.</summary>
public sealed record SheetText(float X, float Y, string Text, SheetFont Font, bool AlignRight = false) : SheetItem;

/// <summary>A thin line, under a column header.</summary>
public sealed record SheetRule(float X1, float Y, float X2) : SheetItem;

/// <summary>A light band behind every second row of a table.</summary>
public sealed record SheetBand(float X, float Y, float Width, float Height) : SheetItem;

/// <summary>The image of the part, as large as fits in this box, centered.</summary>
public sealed record SheetImage(float X, float Y, float Width, float Height) : SheetItem;

/// <summary>Where a row of a table is on its page: a row is never cut, so each row is on one page.</summary>
public sealed record SheetRow(string Table, int Index, float Top, float Bottom);

public sealed class SheetPage
{
    public List<SheetItem> Items { get; } = [];
    public List<SheetRow> Rows { get; } = [];

    /// <summary>All text of the page, line by line, for a test and for a check of the sheet.</summary>
    public IEnumerable<string> Texts => Items.OfType<SheetText>().Select(t => t.Text);
}

/// <summary>The pages of one job sheet, in points, ready for the PDF writer.</summary>
public sealed record SheetDocument(int JobId, Paper Paper, float Width, float Height, float Top, float Bottom, IReadOnlyList<SheetPage> Pages);

/// <summary>
/// UI-11: puts the sheet of layout 162 on pages. In the order of the layout: the heading "part: description", the image
/// of the part, Job Detail, Items on Order and Task Detail. A long table goes on to the next page with its title and its
/// column names again; a row is never cut. Each page has a footer with the job, the time of the data and the page number.
/// </summary>
public static class JobSheetLayout
{
    public const float Margin = 36; // half an inch
    public const float ImageHeight = 220;
    private const float FooterHeight = 18, Gap = 12, RowPad = 3, LineHeight = 12, TitleHeight = 20, HeaderHeight = 15;

    /// <summary>The text widths come from the PDF fonts, so the layout and the PDF agree.</summary>
    public static SheetDocument Build(JobSheet sheet, Paper paper, DateTime readAt, bool hasImage, Func<string, SheetFont, float> measure)
    {
        var (width, height) = PaperSize.Of(paper);
        var page = new Builder(sheet, width, height, measure);
        page.Heading();
        page.Image(hasImage);
        page.JobDetail();
        page.Table("Items on Order", "No lines.",
            [new("Qty", 0.09f, true), new("Product ID", 0.26f), new("Product Description", 0.5f), new("Shipped", 0.15f, true)],
            sheet.Lines.Select(l => new[] { $"{l.PartQuantity}", l.ProductId, l.ProductDescription ?? "", $"{l.PartsShipped}" }).ToList());
        page.Table("Task Detail", "No tasks.",
            [new("Product ID", 0.3f), new("Task", 0.22f), new("Task Status", 0.24f), new("Schedule Date", 0.24f)],
            sheet.Tasks.Select(t => new[] { t.ProductId, t.ProcessId, t.TaskStatusId, Format.DateText(t.ScheduleDate) }).ToList());
        return page.Finish(paper, readAt);
    }

    private sealed record Column(string Name, float Share, bool Right = false);

    private sealed class Builder(JobSheet sheet, float width, float height, Func<string, SheetFont, float> measure)
    {
        private readonly List<SheetPage> _pages = [new()];
        private float _y = Margin;
        private float Left => Margin;
        private float Right => width - Margin;
        private float Bottom => height - Margin - FooterHeight;
        private SheetPage Page => _pages[^1];

        public void Heading()
        {
            var heading = sheet.ProductId is null ? $"Job {sheet.JobId}" : $"{sheet.ProductId}: {sheet.ProductDescription}";
            foreach (var line in Wrap(heading, SheetFont.Heading, Right - Left))
            {
                _y += 20;
                Page.Items.Add(new SheetText(Left, _y, line, SheetFont.Heading));
            }
            _y += 8;
        }

        public void Image(bool hasImage)
        {
            if (hasImage)
            {
                Page.Items.Add(new SheetImage(Left, _y, Right - Left, ImageHeight));
                _y += ImageHeight + Gap;
            }
            else
            {
                Page.Items.Add(new SheetText(Left, _y + 10, "The part has no image.", SheetFont.Small));
                _y += 14 + Gap;
            }
        }

        /// <summary>The nine fields of layout 162, in three columns of label and value.</summary>
        public void JobDetail()
        {
            (string Label, string Value)[][] rows =
            [
                [("Job ID", $"{sheet.JobId}"), ("Customer", sheet.Customer ?? "")],
                [("Job Description", sheet.Description ?? "")],
                [("Status", sheet.JobStatusId ?? ""), ("Priority", $"{sheet.Priority}"), ("Shipping", sheet.ShippingId ?? "")],
                [("Quantity", $"{sheet.QuantityOrdered}"), ("Due Date", Format.DateText(sheet.DueDate)), ("Start Date", Format.DateText(sheet.StartDate))],
            ];
            var labelWidth = rows.SelectMany(r => r).Max(f => measure(f.Label, SheetFont.Label)) + 6;
            var third = (Right - Left) / 3;
            // The heights first: the block stays on one page.
            var heights = rows.Select(row => row.Select((f, i) =>
                Wrap(f.Value, SheetFont.Text, (row.Length == 2 && i == 1 ? 2 * third : row.Length == 1 ? 3 * third : third) - labelWidth - 8).Count)
                .Max() * LineHeight + 2 * RowPad).ToArray();
            KeepTogether(TitleHeight + heights.Sum());
            SectionTitle("Job Detail");
            foreach (var (row, rowHeight) in rows.Zip(heights))
            {
                for (var i = 0; i < row.Length; i++)
                {
                    var x = Left + i * third;
                    var cell = row.Length == 1 ? 3 * third : row.Length == 2 && i == 1 ? 2 * third : third;
                    Page.Items.Add(new SheetText(x + labelWidth - 6, _y + RowPad + 9, row[i].Label, SheetFont.Label, AlignRight: true));
                    var lineY = _y + RowPad + 9;
                    foreach (var line in Wrap(row[i].Value, SheetFont.Text, cell - labelWidth - 8))
                    {
                        Page.Items.Add(new SheetText(x + labelWidth, lineY, line, SheetFont.Text));
                        lineY += LineHeight;
                    }
                }
                _y += rowHeight;
            }
            _y += Gap;
        }

        /// <param name="empty">The text for a table without rows.</param>
        public void Table(string title, string empty, Column[] columns, List<string[]> rows)
        {
            var total = Right - Left;
            var xs = new float[columns.Length];
            for (var i = 1; i < columns.Length; i++) xs[i] = xs[i - 1] + columns[i - 1].Share * total;
            float Cell(int i) => columns[i].Share * total - 8;
            var cells = rows.Select(r => r.Select((text, i) => Wrap(text, SheetFont.Text, Cell(i))).ToArray()).ToList();
            float RowHeight(int r) => cells[r].Max(c => Math.Max(1, c.Count)) * LineHeight + 2 * RowPad;

            // The title, the column names and the first row stay together.
            KeepTogether(TitleHeight + HeaderHeight + (rows.Count > 0 ? RowHeight(0) : LineHeight + 2 * RowPad));
            Header(continued: false);
            if (rows.Count == 0)
            {
                Page.Items.Add(new SheetText(Left + 4, _y + RowPad + 9, empty, SheetFont.Text));
                _y += LineHeight + 2 * RowPad;
            }
            for (var r = 0; r < rows.Count; r++)
            {
                var rowHeight = RowHeight(r);
                if (_y + rowHeight > Bottom)
                {
                    NewPage();
                    Header(continued: true);
                }
                if (r % 2 == 1) Page.Items.Add(new SheetBand(Left, _y, total, rowHeight));
                for (var i = 0; i < columns.Length; i++)
                {
                    var lineY = _y + RowPad + 9;
                    foreach (var line in cells[r][i])
                    {
                        var x = columns[i].Right ? Left + xs[i] + columns[i].Share * total - 4 : Left + xs[i] + 4;
                        Page.Items.Add(new SheetText(x, lineY, line, SheetFont.Text, columns[i].Right));
                        lineY += LineHeight;
                    }
                }
                Page.Rows.Add(new SheetRow(title, r, _y, _y + rowHeight));
                _y += rowHeight;
            }
            _y += Gap;

            void Header(bool continued)
            {
                SectionTitle(continued ? $"{title} (continued)" : title);
                for (var i = 0; i < columns.Length; i++)
                {
                    var x = columns[i].Right ? Left + xs[i] + columns[i].Share * total - 4 : Left + xs[i] + 4;
                    Page.Items.Add(new SheetText(x, _y + 10, columns[i].Name, SheetFont.Header, columns[i].Right));
                }
                _y += HeaderHeight;
                Page.Items.Add(new SheetRule(Left, _y, Right));
            }
        }

        public SheetDocument Finish(Paper paper, DateTime readAt)
        {
            var when = readAt.ToString("g", CultureInfo.CurrentCulture);
            for (var i = 0; i < _pages.Count; i++)
            {
                var y = height - Margin;
                _pages[i].Items.Add(new SheetText(Left, y, $"Job {sheet.JobId} · data of {when}", SheetFont.Small));
                _pages[i].Items.Add(new SheetText(Right, y, $"Page {i + 1} of {_pages.Count}", SheetFont.Small, AlignRight: true));
            }
            return new SheetDocument(sheet.JobId, paper, width, height, Margin, Bottom, _pages);
        }

        private void SectionTitle(string text)
        {
            Page.Items.Add(new SheetText(Left, _y + 14, text, SheetFont.Title));
            _y += TitleHeight;
        }

        private void KeepTogether(float needed)
        {
            if (_y + needed > Bottom && _y > Margin) NewPage();
        }

        private void NewPage()
        {
            _pages.Add(new SheetPage());
            _y = Margin;
            Page.Items.Add(new SheetText(Left, _y + 10, $"Job {sheet.JobId}, {sheet.ProductId}", SheetFont.Small));
            _y += 18;
        }

        /// <summary>The lines of a text in a width. A word that is too long alone is cut by characters.</summary>
        private List<string> Wrap(string text, SheetFont font, float max)
        {
            var lines = new List<string>();
            foreach (var paragraph in text.Replace("\r", "").Split('\n'))
            {
                var line = "";
                foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var candidate = line.Length == 0 ? word : line + " " + word;
                    if (measure(candidate, font) <= max) { line = candidate; continue; }
                    if (line.Length > 0) lines.Add(line);
                    line = word;
                    while (measure(line, font) > max && line.Length > 1)
                    {
                        var cut = line.Length - 1;
                        while (cut > 1 && measure(line[..cut], font) > max) cut--;
                        lines.Add(line[..cut]);
                        line = line[cut..];
                    }
                }
                if (line.Length > 0 || lines.Count == 0) lines.Add(line);
            }
            return lines;
        }
    }
}
