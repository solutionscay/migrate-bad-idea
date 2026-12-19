using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using BadIdea.Client.Pages;
using BadIdea.Client.Records;
using BadIdea.Client.Shared;

namespace BadIdea.Client.Tests;

/// <summary>#17: the small flaws of the shared page frame at the smallest and the largest window.</summary>
public class FrameLayoutTests
{
    private static readonly string[] ListPages = [PageKeys.MasterJobQueue, PageKeys.JobEntry, PageKeys.CutSheetEntry, PageKeys.PartEntry, PageKeys.LaserQueue];

    /// <summary>At 2560x1440 the filter fields stay together at the top, on each page with a filter block.</summary>
    [Fact]
    public Task The_filter_fields_stay_together_at_the_top_at_2560x1440() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await UiSession.OpenAsync(server, 2560, 1440);
        foreach (var key in ListPages)
        {
            model.OpenPage(key);
            UiSession.Settle(window);
            var block = window.GetVisualDescendants().OfType<FilterBlock>().Single(b => b.IsEffectivelyVisible);
            var fields = block.GetVisualDescendants().OfType<Control>()
                .Where(c => c is TextBox or ComboBox && c.IsEffectivelyVisible && c.TemplatedParent is null)
                .Select(c => Box(window, c)).OrderBy(b => b.Top).ToList();
            for (var i = 1; i < fields.Count; i++)
            {
                var gap = fields[i].Top - fields[i - 1].Bottom;
                Assert.True(gap <= 0.8 * fields[i].Height,
                    $"{key}: {gap:0} px between filter fields {i} and {i + 1}; the fields are {fields[i].Height:0} px high.");
            }
        }
        window.Close();
    });

    /// <summary>At 2560x1440 the two panels of Settings have the size of their contents, not of the page.</summary>
    [Fact]
    public Task The_Settings_panels_have_the_size_of_their_contents_at_2560x1440() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await UiSession.OpenAsync(server, 2560, 1440);
        model.OpenPage(PageKeys.Settings);
        UiSession.Settle(window);
        var view = window.GetLogicalDescendants().OfType<SettingsView>().Single();
        foreach (var panel in view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("panel")))
        {
            var contents = panel.GetVisualDescendants().OfType<Control>()
                .Where(c => c is TextBlock or Button or TextBox && c.IsEffectivelyVisible && c.TemplatedParent is null).Select(c => Box(window, c)).ToList();
            var used = contents.Max(c => c.Bottom) - contents.Min(c => c.Top);
            Assert.True(panel.Bounds.Height <= used + 120, $"A panel is {panel.Bounds.Height:0} px high for {used:0} px of contents.");
            Assert.True(panel.Bounds.Width <= 1700, $"A panel is {panel.Bounds.Width:0} px wide.");
        }
        window.Close();
    });

    /// <summary>At 1024x700 a text of a list row that ends with "..." has a tooltip with the full text.</summary>
    [Fact]
    public Task A_shortened_text_in_a_list_row_has_a_tooltip_with_the_full_text_at_1024x700() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, laser) = await UiSession.OpenAsync(server, 1024, 700);
        var list = Named<ListBox>(window, "Laser queue");
        var texts = list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.TextTrimming != Avalonia.Media.TextTrimming.None && t.IsEffectivelyVisible).ToList();
        Assert.Equal(laser.Queue.Items.Count, texts.Count); // the description of each row
        foreach (var text in texts)
        {
            Assert.False(string.IsNullOrEmpty(text.Text));
            Assert.Equal(text.Text, ToolTip.GetTip(text));
        }
        window.Close();
    });

    /// <summary>At 1024x700, with the laser queue sorted by Laser Status, the sort arrow shows completely and touches nothing.</summary>
    [Fact]
    public Task The_sort_arrow_shows_completely_at_1024x700() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, laser) = await UiSession.OpenAsync(server, 1024, 700);
        var view = window.GetVisualDescendants().OfType<LaserQueueView>().Single();
        var headers = view.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("sort")).ToList();
        UiSession.Click(window, headers.Single(b => (b.DataContext as ListColumn)?.Name == "Laser Status"));
        Assert.Equal("Laser Status", laser.Queue.Columns.Single(c => c.IsDescending is not null).Name);
        foreach (var header in headers)
        {
            var button = Box(window, header);
            foreach (var text in header.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)))
            {
                var box = Box(window, text);
                var needed = text.TextLayout.WidthIncludingTrailingWhitespace;
                Assert.True(text.TextTrimming != Avalonia.Media.TextTrimming.None || needed <= text.Bounds.Width + 0.5,
                    $"\"{text.Text}\" needs {needed:0.0} px and has {text.Bounds.Width:0.0}.");
                Assert.True(box.Left >= button.Left - 0.5 && box.Right <= button.Right + 0.5, $"\"{text.Text}\" at {box} is outside its header {button}.");
            }
        }
        var arrow = headers.Single(b => (b.DataContext as ListColumn)?.Name == "Laser Status").GetVisualDescendants().OfType<TextBlock>()
            .Single(t => t.Text is "▲" or "▼" || t.Text?.EndsWith('▲') == true);
        Assert.True(arrow.TextTrimming == Avalonia.Media.TextTrimming.None, "The arrow is never shortened.");
        window.Close();
    });

    /// <summary>At 1024x700 with the notice of a lost connection, the panels of the laser queue do not scroll and Start shows.</summary>
    [Fact]
    public Task The_action_buttons_show_without_a_scroll_when_the_connection_is_lost_at_1024x700() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await UiSession.OpenAsync(server, 1024, 700);
        model.ConnectionText = "The connection to the server is lost. Trying again...";
        model.HasConnectionProblem = true; // the notice of a lost connection, without a lost connection
        UiSession.Settle(window);
        Assert.True(model.ShowConnectionNotice);
        var view = window.GetVisualDescendants().OfType<LaserQueueView>().Single();
        foreach (var scroll in view.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible && s.TemplatedParent is not ListBox))
            Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5, $"The panels scroll: extent {scroll.Extent}, viewport {scroll.Viewport}.");
        var start = view.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Start" && b.IsEffectivelyVisible);
        var box = Box(window, start);
        var visible = box.Intersect(new Rect(window.ClientSize));
        foreach (var parent in start.GetVisualAncestors().OfType<Visual>())
            if (parent.ClipToBounds && parent != window) visible = visible.Intersect(Box(window, parent));
        Assert.True(visible.Height >= box.Height - 0.5 && visible.Width >= box.Width - 0.5, $"Start at {box} shows only {visible}.");
        window.Close();
    });

    private static Rect Box(Visual window, Visual control) =>
        new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(window)!.Value);

    private static T Named<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => AutomationProperties.GetName(c) == name && c.IsEffectivelyVisible);
}
