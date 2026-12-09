using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;

namespace BadIdea.Client;

/// <summary>
/// Puts the parts of a page below each other at the full width, and divides the full height between them.
/// When the height is less than the minimums, the last part gets the rest. It must scroll.
/// </summary>
public class PageRows : Panel
{
    /// <summary>The share of each part in the height.</summary>
    public AvaloniaList<double> Shares { get; set; } = [];

    /// <summary>The minimum height of each part.</summary>
    public AvaloniaList<double> Minimums { get; set; } = [];

    protected override Size MeasureOverride(Size available)
    {
        var heights = Heights(available.Height);
        for (var i = 0; i < Children.Count; i++) Children[i].Measure(available.WithHeight(heights[i]));
        return new Size(Children.Max(c => c.DesiredSize.Width), Children.Sum(c => c.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size size)
    {
        var (heights, y) = (Heights(size.Height), 0.0);
        for (var i = 0; i < Children.Count; y += heights[i++])
            Children[i].Arrange(new Rect(0, y, size.Width, heights[i]));
        return size;
    }

    private double[] Heights(double total)
    {
        var heights = new double[Children.Count];
        if (double.IsInfinity(total)) return Minimums.ToArray();
        var (rest, shares) = (total, Shares.Sum());
        var minimumsBelow = Minimums.Sum();
        for (var i = 0; i < heights.Length; i++)
        {
            minimumsBelow -= Minimums[i];
            var wanted = Math.Min(rest * Shares[i] / shares, rest - minimumsBelow);
            heights[i] = i == heights.Length - 1 ? rest : Math.Round(Math.Min(Math.Max(wanted, Minimums[i]), rest));
            rest -= heights[i];
            shares -= Shares[i];
        }
        return heights;
    }
}
