using Avalonia.Controls.Presenters;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using BadIdea.Client.Pages;
using BadIdea.Client.Records;
using BadIdea.Client.Shared;

namespace BadIdea.Client.Tests;

/// <summary>The frame and the page switch, in the real window against a real server.</summary>
public class PageTests
{
    [Fact]
    public Task The_main_window_has_only_the_frame_the_navigation_bar_and_the_current_page() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await UiSession.OpenAsync(server);

        var frame = Assert.IsType<PageFrame>(window.Content);
        var dock = Assert.IsType<DockPanel>(frame.Child);
        Assert.Collection(dock.Children, c => Assert.IsType<NavigationBar>(c), c => Assert.IsType<PageHost>(c));
        var host = (PageHost)dock.Children[1];
        Assert.IsType<LaserQueueView>(host.CurrentView);
        Assert.Same(model.CurrentPage, host.CurrentView!.DataContext);
        Assert.Equal("Bad Idea - Laser Queue", window.Title);
        window.Close();
    });

    [Fact]
    public Task The_laser_queue_uses_the_shared_parts() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, _, laser) = await UiSession.OpenAsync(server);
        var view = window.GetLogicalDescendants().OfType<LaserQueueView>().Single();
        var parts = view.GetLogicalDescendants().ToList();

        Assert.Single(parts.OfType<RecordToolbar>());
        var filter = Assert.Single(parts.OfType<FilterBlock>());
        Assert.Equal("Laser Queue", filter.Title);
        Assert.Same(laser.Header, Assert.Single(parts.OfType<JobDetailPanel>()).DataContext);
        Assert.Equal(laser.Job, laser.Header.Job);
        Assert.Equal(laser.Job, Assert.Single(parts.OfType<ItemsOnOrderPanel>()).DataContext);
        var image = Assert.Single(parts.OfType<ImagePanel>());
        Assert.Equal("Cut Sheet Image", image.Title);
        Assert.NotNull(image.Source);
        // The styles are in the application, not in the window: a later window or page has the same look.
        Assert.Empty(window.Styles);
        Assert.True(App.Current!.TryGetResource(typeof(FilterBlock), null, out var theme) && theme is Avalonia.Styling.ControlTheme,
            "The application has the shared styles, with the look of the filter block.");
        window.Close();
    });

    [Fact]
    public Task A_button_whose_page_exists_opens_it_and_the_others_are_disabled() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await UiSession.OpenAsync(server);
        var buttons = window.GetLogicalDescendants().OfType<NavigationBar>().Single().PageButtons.ToList();

        Assert.Equal(17, buttons.Count); // the 16 screen buttons of the FileMaker bar, and Settings
        foreach (var button in buttons)
        {
            var key = (string)button.CommandParameter!;
            Assert.Equal(model.HasPage(key), button.IsEffectivelyEnabled);
        }
        Assert.Equal([PageKeys.CutSheetEntry, PageKeys.JobEntry, PageKeys.MasterJobQueue, PageKeys.PartEntry, "queue/blast", "queue/brake", "queue/finishing",
            PageKeys.LaserQueue, "queue/tap", "queue/weld", PageKeys.Settings], buttons.Where(b => b.IsEffectivelyEnabled).Select(b => (string)b.CommandParameter!).Order());
        foreach (var button in buttons.Where(b => b.IsEffectivelyEnabled))
        {
            UiSession.Click(window, button);
            Assert.Equal(button.CommandParameter, model.CurrentPageKey);
            Assert.Contains("current", button.Classes);
            Assert.Single(buttons, b => b.Classes.Contains("current"));
        }
        window.Close();
    });

    /// <summary>
    /// The button of the open page is the only one that looks different. An enabled button of a page that is not open
    /// looks like the others. On Settings no screen button is marked, only the gear.
    /// </summary>
    [Fact]
    public Task Only_the_button_of_the_open_page_looks_marked() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await UiSession.OpenAsync(server);
        var buttons = window.GetLogicalDescendants().OfType<NavigationBar>().Single().PageButtons.ToList();
        var gear = buttons.Single(b => (string)b.CommandParameter! == PageKeys.Settings);
        var screens = buttons.Where(b => b != gear).ToList();
        var gearNormal = Look(gear);

        foreach (var open in buttons.Where(b => b.IsEffectivelyEnabled).ToList())
        {
            UiSession.Click(window, open);
            UiSession.Settle(window);
            var key = (string)open.CommandParameter!;
            Assert.Equal(key, model.CurrentPageKey);
            var usual = screens.GroupBy(Look).OrderByDescending(g => g.Count()).First().Key;
            var marked = screens.Where(b => Look(b) != usual).Select(b => (string)b.CommandParameter!).ToList();
            if (key == PageKeys.Settings)
            {
                Assert.Empty(marked);
                Assert.NotEqual(gearNormal, Look(gear));
            }
            else
            {
                Assert.Equal([key], marked);
                Assert.Equal(gearNormal, Look(gear));
            }
        }
        window.Close();
    });

    /// <summary>The background that the button shows.</summary>
    private static string Look(Button button) =>
        button.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter").Background
            is Avalonia.Media.ISolidColorBrush brush ? brush.Color.ToString() : "none";

    [Fact]
    public Task Settings_and_back_keeps_the_filter_and_the_selected_job_of_the_laser_queue() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, laser) = await UiSession.OpenAsync(server);
        var bar = window.GetLogicalDescendants().OfType<NavigationBar>().Single();
        Button Nav(string key) => bar.PageButtons.Single(b => (string)b.CommandParameter! == key);
        var view = window.GetLogicalDescendants().OfType<LaserQueueView>().Single();

        // A person types a product filter and selects a job in the list.
        var product = view.GetLogicalDescendants().OfType<TextBox>().Single(t => Avalonia.Automation.AutomationProperties.GetName(t) == "Filter by product");
        product.Text = "BRENT2";
        UiSession.Settle(window);
        var list = view.GetLogicalDescendants().OfType<ListBox>().Single(l => Avalonia.Automation.AutomationProperties.GetName(l) == "Laser queue");
        Assert.True(laser.Queue.Items.Count is > 0 and < 6, $"The filter shows {laser.Queue.Items.Count} of 6 jobs.");
        var chosen = laser.Queue.Items.Last();
        UiSession.Click(window, list.ContainerFromItem(chosen)!);
        await UiSession.WaitForAsync(() => laser.Job?.JobId == chosen.JobId, "the job detail of the selected job");
        var rows = laser.Queue.Items.Select(r => r.JobId).ToList();

        UiSession.Click(window, Nav(PageKeys.Settings));
        Assert.IsType<SettingsPage>(model.CurrentPage);
        Assert.Equal("Bad Idea - Settings", window.Title);
        Assert.False(view.IsVisible);
        var settings = window.GetLogicalDescendants().OfType<SettingsView>().Single();
        Assert.True(settings.IsEffectivelyVisible);

        UiSession.Click(window, Nav(PageKeys.LaserQueue));
        Assert.Same(laser, model.CurrentPage);
        Assert.Same(view, window.GetLogicalDescendants().OfType<LaserQueueView>().Single()); // the same view, not a new one
        Assert.True(view.IsEffectivelyVisible);
        Assert.False(settings.IsVisible);
        Assert.Equal("BRENT2", product.Text);
        Assert.Equal("BRENT2", laser.FilterProduct);
        Assert.Equal(rows, laser.Queue.Items.Select(r => r.JobId));
        Assert.Equal(chosen.JobId, laser.Queue.Selected?.JobId);
        Assert.Equal(chosen.JobId, (list.SelectedItem as Contracts.LaserQueueRow)?.JobId);
        Assert.Equal(chosen.JobId, laser.Job?.JobId);

        // Close settings and Escape also go back to the page that was open.
        UiSession.Click(window, Nav(PageKeys.Settings));
        UiSession.Click(window, settings.GetLogicalDescendants().OfType<Button>().Single(b => b.Content as string == "Close settings"));
        Assert.Same(laser, model.CurrentPage);
        Assert.Equal(chosen.JobId, laser.Queue.Selected?.JobId);
        window.Close();
    });
}
