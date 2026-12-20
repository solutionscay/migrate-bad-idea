using System.ComponentModel;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using BadIdea.Client.Pages;
using BadIdea.Client.Shared;
using BadIdea.Contracts;

namespace BadIdea.Client.Tests;

/// <summary>
/// #24: Enter in Due Date saves once. Enter starts the save; the box is disabled while it saves and loses the focus,
/// and the lost focus must not send a second save with the old version (a false "A different client changed job N").
/// </summary>
public class EnterDueDateTests
{
    [Fact]
    public Task Enter_in_the_due_date_of_the_shared_Job_Detail_panel_saves_once() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, laser) = await UiSession.OpenAsync(server, 1400, 860);
        ToolTip.SetServiceEnabled(window, false);
        await UiSession.WaitForAsync(() => laser.Header.ShippingChoices.Count > 0, "the lists of Job Detail");

        // The Laser Queue.
        laser.Queue.Selected = laser.Queue.Items.Single(r => r.JobId == 1019);
        await UiSession.WaitForAsync(() => laser.Job?.JobId == 1019 && laser.Header.Job?.JobId == 1019, "job 1019");
        await EnterDueDateAsync(window, laser.Header, () => laser.Job?.DueDate, new DateOnly(2027, 2, 3), 1019);

        // A station queue: the same panel.
        model.OpenPage(PageKeys.Queue("brake"));
        var brake = (StationQueuePage)model.GetPage(PageKeys.Queue("brake"));
        await UiSession.WaitForAsync(() => brake.Queue.Items.Count > 0 && brake.Header.ShippingChoices.Count > 0, "the Brake Queue");
        brake.Queue.Selected = brake.Queue.Items.Single(r => r.JobId == 1015 && r.ProductId == "BRENT2");
        await UiSession.WaitForAsync(() => brake.TaskDetail?.JobId == 1015 && brake.Header.Job?.JobId == 1015, "1015 BRENT2");
        await EnterDueDateAsync(window, brake.Header, () => brake.Header.Job?.DueDate, new DateOnly(2027, 5, 6), 1015);
        window.Close();
    });

    [Fact]
    public Task Enter_in_the_due_date_of_Job_Entry_saves_once() => UiSession.RunAsync(async () =>
    {
        using var server = new TestServer();
        var (window, model, _) = await UiSession.OpenAsync(server, 1400, 860);
        ToolTip.SetServiceEnabled(window, false);
        model.OpenPage(PageKeys.JobEntry);
        var page = (JobEntryPage)model.GetPage(PageKeys.JobEntry);
        await UiSession.WaitForAsync(() => page.Jobs.Items.Count > 0 && page.Products.Count > 0 && page.Job is not null, "the job list");
        await page.NewJobCommand.ExecuteAsync(null);
        await UiSession.WaitForAsync(() => page.Job?.JobId == 1024, "the new job 1024");
        UiSession.Settle(window);

        var messages = Record(page, nameof(JobEntryPage.Message), () => page.Message);
        var box = window.GetLogicalDescendants().OfType<TextBox>().Single(t => AutomationProperties.GetName(t) == "Due date" && t.IsEffectivelyVisible);
        var due = new DateOnly(2027, 4, 5);
        await ScheduleFieldTests.CommitAsync(window, box, Format.DateText(due));
        await UiSession.WaitForAsync(() => page.Job?.DueDate == due && !page.IsWorking, "the due date saved");
        Pump(window);
        Assert.DoesNotContain(messages, m => m is not null);
        Assert.Equal(due, page.Job!.DueDate);
        window.Close();
    });

    private static async Task EnterDueDateAsync(Window window, JobHeaderEditor header, Func<DateOnly?> shown, DateOnly due, int jobId)
    {
        var messages = Record(header, nameof(JobHeaderEditor.Message), () => header.Message);
        UiSession.Settle(window);
        var box = window.GetLogicalDescendants().OfType<TextBox>().Single(t => t.Name == "DueDateBox" && t.IsEffectivelyVisible);
        await ScheduleFieldTests.CommitAsync(window, box, Format.DateText(due));
        await UiSession.WaitForAsync(() => shown() == due && !header.IsWorking, $"job {jobId}: the due date saved");
        Pump(window); // a second save, if one went out, has its answer now
        Assert.Equal([$"Job {jobId} is saved."], messages.Where(m => m is not null));
        Assert.False(header.IsMessageRefusal);
    }

    /// <summary>Every value that the property takes from now on.</summary>
    private static List<string?> Record(INotifyPropertyChanged source, string property, Func<string?> value)
    {
        var values = new List<string?>();
        source.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == property) values.Add(value());
        };
        return values;
    }

    private static void Pump(Window window)
    {
        for (var i = 0; i < 40; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(25);
        }
        UiSession.Settle(window);
    }
}
