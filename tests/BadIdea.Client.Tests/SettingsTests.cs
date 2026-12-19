using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using BadIdea.Client.Pages;

namespace BadIdea.Client.Tests;

/// <summary>Settings and the way back to the page that was open, with the mouse and with the keyboard (#14).</summary>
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

    private static Button Nav(Window window, string key) =>
        window.GetLogicalDescendants().OfType<NavigationBar>().Single().PageButtons.Single(b => (string)b.CommandParameter! == key);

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
