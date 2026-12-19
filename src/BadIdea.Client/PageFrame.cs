using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;

namespace BadIdea.Client;

/// <summary>
/// The frame of all pages. It fills the window and gives the pages their sizes as resources, so that text and
/// controls grow moderately in a large window and take less room in a small one.
/// </summary>
public class PageFrame : Decorator
{
    // The window size that the design is made for. All sizes below are for this size.
    private const double DesignWidth = 1400, DesignHeight = 860;

    public PageFrame()
    {
        Classes.Add("page");
        SetSizes(new Size(DesignWidth, DesignHeight));
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        SetSizes(e.NewSize);
    }

    private void SetSizes(Size window)
    {
        var fit = Math.Clamp(Math.Min(window.Width / DesignWidth, window.Height / DesignHeight), 0.7, 2.2);
        // Text grows slower than the window, so the lists and the image get most of a larger window.
        var text = fit > 1 ? 1 + (fit - 1) * 0.6 : 1;
        var control = fit > 1 ? text : 1 - (1 - fit) * 0.5;
        var spacious = fit > 1 ? text : fit;

        TextElement.SetFontSize(this, 13 * text);
        Set("SmallTextSize", 12 * text);
        Set("TableTextSize", fit > 1 ? 13 * text : 13 - (1 - fit) * 4.8); // 12 at the minimum size
        Set("ControlContentThemeFontSize", 13 * text); // the text of the Fluent buttons and boxes
        Set("PanelTitleSize", 17 * control);
        Set("PageTitleSize", fit > 1 ? 38 * text : 38 - (1 - fit) * 47);
        Set("ActionTextSize", 20 * control);
        Set("FieldHeight", 24 * control);
        Set("RowHeight", 26 * control);
        Set("ControlHeight", 32 * control);
        Set("ToolHeight", 26 * control);
        // A filter row is not higher than this, so the fields stay together in a large window. It grows slower than the fields.
        Set("FilterRowMaxHeight", 64 * (1 + (control - 1) * 0.25));
        Set("BarButtonHeight", 34 * text); // two lines of text
        Set("BarHeight", 34 * text + 6);
        Set("ActionHeight", 64 * (fit > 1 ? text : fit));
        Set("IconSize", 18 * text);
        Set("SmallIconSize", 11 * text);
        Set("DotSize", 10 * text);
        Set("OperatorWidth", 140 * text);
        Set("FilterWidth", fit > 1 ? 260 * text : 260 - (1 - fit) * 320);
        Set("QuickFindWidth", fit > 1 ? 210 * text : 210 - (1 - fit) * 260);
        Resources["ToolPadding"] = new Thickness(8 * control * control, 0);
        Resources["ToolRuleMargin"] = new Thickness(8 * spacious * spacious, 0);
    }

    private void Set(string name, double value) => Resources[name] = Math.Round(value, 1);
}
