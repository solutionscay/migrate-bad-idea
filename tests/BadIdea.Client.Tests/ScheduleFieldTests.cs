using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using BadIdea.Client.Pages;
using BadIdea.Contracts;

namespace BadIdea.Client.Tests;

/// <summary>#11: the schedule fields of the queue screens (UI-07 Laser and Laser Date, UI-08 the station date).</summary>
public class ScheduleFieldTests
{
    /// <summary>
    /// UI-07 and UI-08: the laser and the laser date of the Laser Queue, and the station date of a Station Queue, can
    /// change while the server permits it; a completed task and a job past the laser cannot.
    /// </summary>
    [Fact]
    public Task The_queue_screens_edit_the_laser_the_laser_date_and_the_station_date() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, queue) = await OpenAsync(server);
        queue.Queue.Selected = queue.Queue.Items.Single(r => r.JobId == 1018);
        await UiSession.WaitForAsync(() => queue.Job?.JobId == 1018 && queue.Schedule.Job?.JobId == 1018 && queue.Schedule.LaserChoices.Count > 0, "job 1018");
        UiSession.Settle(window);
        var view = View<LaserQueueView>(window);
        Assert.True(Named<ComboBox>(view, "Laser").IsEffectivelyEnabled);
        Assert.True(Named<TextBox>(view, "Laser date").IsEffectivelyEnabled);
        await CommitAsync(window, Named<TextBox>(view, "Laser date"), Format.DateText(new DateOnly(2024, 5, 2)));
        await UiSession.WaitForAsync(() => queue.Queue.Items.Single(r => r.JobId == 1018).LaserScheduleDate == new DateOnly(2024, 5, 2), "the new laser date in the queue");
        var other = queue.Schedule.LaserChoices.FirstOrDefault(l => l != queue.Job!.LaserId);
        if (other is not null)
        {
            Named<ComboBox>(view, "Laser").SelectedItem = other;
            await UiSession.WaitForAsync(() => queue.Job?.LaserId == other, "the new laser");
        }
        queue.ShowCompleted = true;
        await UiSession.WaitForAsync(() => queue.Queue.Items.Any(r => r.JobId == 1006), "the completed jobs");
        queue.Queue.Selected = queue.Queue.Items.Single(r => r.JobId == 1006);
        await UiSession.WaitForAsync(() => queue.Schedule.Job?.JobId == 1006, "job 1006");
        UiSession.Settle(window);
        Assert.False(Named<ComboBox>(view, "Laser").IsEffectivelyEnabled);
        Assert.False(Named<TextBox>(view, "Laser date").IsEffectivelyEnabled);

        model.OpenPage(PageKeys.Queue("brake"));
        var brake = (StationQueuePage)model.GetPage(PageKeys.Queue("brake"));
        await UiSession.WaitForAsync(() => brake.Queue.Items.Count > 0, "the Brake queue");
        brake.Queue.Selected = brake.Queue.Items.Single(r => r.JobId == 1015 && r.ProductId == "BRENT2");
        await UiSession.WaitForAsync(() => brake.Date.Task?.JobId == 1015 && brake.Date.CanEdit, "1015 BRENT2");
        UiSession.Settle(window);
        var station = View<StationQueueView>(window);
        await CommitAsync(window, Named<TextBox>(station, "Brake Date"), Format.DateText(new DateOnly(2024, 4, 22)));
        await UiSession.WaitForAsync(() => brake.Queue.Items.Single(r => r.JobId == 1015 && r.ProductId == "BRENT2").ScheduleDate == new DateOnly(2024, 4, 22),
            "the new Brake date in the queue");
        brake.ShowCompleted = true;
        await UiSession.WaitForAsync(() => brake.Queue.Items.Any(r => r.TaskStatus == TaskStates.Completed), "the completed tasks");
        brake.Queue.Selected = brake.Queue.Items.First(r => r.TaskStatus == TaskStates.Completed);
        await UiSession.WaitForAsync(() => brake.Date.Task?.TaskStatus == TaskStates.Completed, "a completed task");
        UiSession.Settle(window);
        Assert.False(Named<TextBox>(station, "Brake Date").IsEffectivelyEnabled);
        window.Close();
    });

    private static async Task<(MainWindow Window, MainViewModel Model, LaserQueuePage Laser)> OpenAsync(TestServer server)
    {
        var opened = await UiSession.OpenAsync(server);
        ToolTip.SetServiceEnabled(opened.Window, false); // the test mouse moves and clicks at once; an open tooltip can take a click
        return opened;
    }

    /// <summary>Types a value and presses Enter, as a person does. The box saves on Enter (CommitBox).</summary>
    internal static async Task CommitAsync(Window window, TextBox box, string text)
    {
        box.Focus();
        await UiSession.WaitForAsync(() => box.IsFocused, "the focus in the box");
        box.Text = text;
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        UiSession.Settle(window);
    }

    internal static T View<T>(Window window) where T : Control =>
        window.GetLogicalDescendants().OfType<T>().Single(v => v.IsEffectivelyVisible);

    internal static T Named<T>(Control parent, string name) where T : Control =>
        parent.GetLogicalDescendants().OfType<T>().Single(c => AutomationProperties.GetName(c) == name);
}
