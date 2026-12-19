using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using BadIdea.Client.Pages;

namespace BadIdea.Client.Tests;

/// <summary>Settings and the way back to the page that was open, with the mouse and with the keyboard (#14, #15).</summary>
public class SettingsTests
{
    private const int Rounds = 200;

    /// <summary>
    /// #14: one click on Queues > Laser did not close Settings, one time. Settings opens and goes back 200 times with the
    /// mouse (the gear, then Queues > Laser) and 200 times with the keyboard (Enter on the gear, then Enter on Queues >
    /// Laser, or Esc), and each time the page changes at once.
    /// </summary>
    [Fact]
    public Task Settings_opens_and_goes_back_200_times_by_mouse_and_by_keyboard() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, laser) = await UiSession.OpenAsync(server, 1024, 700);
        var gear = Nav(window, PageKeys.Settings);
        var queue = Nav(window, PageKeys.LaserQueue);

        for (var i = 1; i <= Rounds; i++)
        {
            UiSession.Click(window, gear);
            Assert.True(model.CurrentPage is SettingsPage, $"Mouse, round {i}: the gear did not open Settings.");
            UiSession.Click(window, queue);
            Assert.True(model.CurrentPage == laser, $"Mouse, round {i}: Queues > Laser did not close Settings.");
            Assert.True(window.GetLogicalDescendants().OfType<LaserQueueView>().Single().IsEffectivelyVisible, $"Mouse, round {i}: the queue is not shown.");
        }

        for (var i = 1; i <= Rounds; i++)
        {
            Press(window, gear, PhysicalKey.Enter);
            Assert.True(model.CurrentPage is SettingsPage, $"Keyboard, round {i}: Enter on the gear did not open Settings.");
            if (i % 2 == 0) Press(window, queue, PhysicalKey.Enter);
            else Key(window, PhysicalKey.Escape);
            Assert.True(model.CurrentPage == laser, $"Keyboard, round {i}: {(i % 2 == 0 ? "Enter on Queues > Laser" : "Esc")} did not close Settings.");
        }
        window.Close();
    });

    /// <summary>
    /// #15: Esc closes Settings after Test connection, for a good and for a bad address, and Tab continues from the button
    /// to the next control, Close settings, and not from the start of the window.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Esc_closes_Settings_after_Test_connection_and_Tab_continues_from_the_button(bool good) => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, laser) = await UiSession.OpenAsync(server);
        UiSession.Click(window, Nav(window, PageKeys.Settings));
        var settings = (SettingsPage)model.CurrentPage!;
        var view = window.GetLogicalDescendants().OfType<SettingsView>().Single();
        if (!good) settings.ServerAddress = "http://127.0.0.1:1/";
        var test = ButtonWithText(view, "Test connection");
        var next = ButtonWithText(view, "Close settings"); // the next control in the Tab order

        UiSession.Click(window, test);
        await UiSession.WaitForAsync(() => settings.AddressResult is { } text && text != "Testing...", "the result of the test");
        UiSession.Settle(window);
        Assert.Equal(!good, settings.IsAddressResultBad);
        Assert.Same(test, window.FocusManager?.GetFocusedElement());

        Key(window, PhysicalKey.Tab);
        Assert.Same(next, window.FocusManager?.GetFocusedElement());

        UiSession.Click(window, test);
        await UiSession.WaitForAsync(() => settings.AddressResult is { } text && text != "Testing...", "the result of the second test");
        UiSession.Settle(window);
        Key(window, PhysicalKey.Escape);
        Assert.Same(laser, model.CurrentPage);
        window.Close();
    });

    /// <summary>#15: Esc closes Settings after a failed Connect.</summary>
    [Fact]
    public Task Esc_closes_Settings_after_a_failed_Connect() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, laser) = await UiSession.OpenAsync(server);
        UiSession.Click(window, Nav(window, PageKeys.Settings));
        var settings = (SettingsPage)model.CurrentPage!;
        var view = window.GetLogicalDescendants().OfType<SettingsView>().Single();
        settings.ServerAddress = "http://127.0.0.1:1/";
        UiSession.Click(window, ButtonWithText(view, "Connect"));
        await UiSession.WaitForAsync(() => model.HasConnectionProblem, "the failed connection");
        UiSession.Settle(window);
        Key(window, PhysicalKey.Escape);
        Assert.Same(laser, model.CurrentPage);

        // Connect to the test server again, so that no retry runs after the test.
        UiSession.Click(window, Nav(window, PageKeys.Settings));
        settings.ServerAddress = server.Address.ToString();
        UiSession.Click(window, ButtonWithText(view, "Connect"));
        await UiSession.WaitForAsync(() => model.IsConnected && model.CurrentPage == laser, "connected again");
        window.Close();
    });

    private static Button Nav(Window window, string key) =>
        window.GetLogicalDescendants().OfType<NavigationBar>().Single().PageButtons.Single(b => (string)b.CommandParameter! == key);

    private static Button ButtonWithText(Control view, string text) =>
        view.GetLogicalDescendants().OfType<Button>().Single(b => b.Content as string == text);

    /// <summary>The focus on the control, then a key, as a person who goes there with Tab.</summary>
    private static void Press(Window window, Control control, PhysicalKey key)
    {
        control.Focus(NavigationMethod.Tab);
        Key(window, key);
    }

    private static void Key(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        UiSession.Settle(window);
    }
}
