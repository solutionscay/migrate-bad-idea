using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using BadIdea.Client.Pages;
using BadIdea.Client.Shared;

namespace BadIdea.Client.Tests;

/// <summary>The laser queue at the smallest window, at full HD and at 2560x1440, measured with the real font.</summary>
public class LayoutTests
{
    /// <summary>More empty space than this at the right or the bottom of the page is dead space.</summary>
    private const double MaxGap = 32;

    [Theory]
    [InlineData(1024, 700)]
    [InlineData(1400, 860)]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)]
    public Task Nothing_is_cut_off_and_the_page_fills_the_window(int width, int height) => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, laser) = await UiSession.OpenAsync(server, width, height);
        laser.Message = "Job 1021: The laser step is complete."; // the space for a message is also in the layout
        UiSession.Settle(window);
        Assert.Equal(new Size(width, height), window.ClientSize);

        var view = window.GetVisualDescendants().OfType<LaserQueueView>().Single();
        Assert.Empty(CutOff(window, view));

        // The panels and the columns fit without a scroll bar. Only a list scrolls its rows.
        foreach (var scroll in view.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible && s.TemplatedParent is not ListBox))
        {
            Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 0.5 && scroll.Extent.Height <= scroll.Viewport.Height + 0.5,
                $"{Describe(scroll)} scrolls: extent {scroll.Extent}, viewport {scroll.Viewport}.");
        }

        // No dead space: the list reaches the right side, the panels reach the right side and the bottom.
        var list = view.GetVisualDescendants().OfType<ListBox>().Single(l => Avalonia.Automation.AutomationProperties.GetName(l) == "Laser queue");
        var listBox = Box(window, list);
        Assert.InRange(width - listBox.Right, 0, MaxGap);
        var rowHeight = list.ContainerFromIndex(0)!.Bounds.Height;
        Assert.True(list.Bounds.Height >= 5 * rowHeight, $"The list shows {list.Bounds.Height / rowHeight:0.0} rows; at least 5 must show.");
        var panels = view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("panel")).Select(b => Box(window, b)).ToList();
        Assert.InRange(width - panels.Max(p => p.Right), 0, MaxGap);
        Assert.InRange(height - panels.Max(p => p.Bottom), 0, MaxGap);
        Assert.InRange(panels.Min(p => p.Left), 0, MaxGap);

        // The cut sheet image fills its panel in one direction.
        var image = view.GetVisualDescendants().OfType<ImagePanel>().Single().GetVisualDescendants().OfType<Image>().Single();
        var frame = (Control)image.GetVisualParent()!;
        Assert.True(image.Bounds.Width >= frame.Bounds.Width - 20 || image.Bounds.Height >= frame.Bounds.Height - 20,
            $"The image is {image.Bounds.Size} in a frame of {frame.Bounds.Size}.");
        window.Close();
    });

    private static Rect Box(Visual window, Visual control) =>
        new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(window)!.Value);

    /// <summary>The controls of the page that are not shown in full: outside the window, clipped by a parent, or text that does not fit.</summary>
    private static List<string> CutOff(Window window, Control root)
    {
        var problems = new List<string>();
        var shown = new Rect(window.ClientSize);
        foreach (var control in root.GetVisualDescendants().OfType<Control>())
        {
            if (!control.IsEffectivelyVisible || control.Bounds.Width <= 0 || control.Bounds.Height <= 0) continue;
            if (control is not (TextBlock or Button or TextBox or ComboBox or CheckBox or Image) && !control.Classes.Contains("field")) continue;
            if (control.FindAncestorOfType<ListBoxItem>() is not null) continue; // a row of a list: the list scrolls to it
            if (control.FindAncestorOfType<ScrollBar>() is not null) continue;
            var box = Box(window, control);

            // Every parent that clips (a cell, a list, a scroll viewer) must show the whole control.
            var visible = box.Intersect(shown);
            foreach (var parent in control.GetVisualAncestors().OfType<Visual>())
                if (parent.ClipToBounds && parent != window) visible = visible.Intersect(Box(window, parent));
            if (visible.Width < box.Width - 0.5 || visible.Height < box.Height - 0.5)
                problems.Add($"{Describe(control)} at {box} shows only {visible}");

            // A text that does not fit, without the "..." that the list columns use on purpose.
            if (control is TextBlock { TextTrimming: var trimming, TextWrapping: TextWrapping.NoWrap } text && text.Text is { Length: > 0 }
                && trimming == TextTrimming.None && text.TextLayout.WidthIncludingTrailingWhitespace > text.Bounds.Width + 0.5)
                problems.Add($"{Describe(control)} needs {text.TextLayout.WidthIncludingTrailingWhitespace:0.0} and has {text.Bounds.Width:0.0}");
        }
        return problems;
    }

    private static string Describe(Control control) => control switch
    {
        TextBlock t => $"Text \"{t.Text}\"",
        ContentControl { Content: string s } c => $"{c.GetType().Name} \"{s}\"",
        _ => $"{control.GetType().Name} {control.Name ?? Avalonia.Automation.AutomationProperties.GetName(control)}",
    };
}
