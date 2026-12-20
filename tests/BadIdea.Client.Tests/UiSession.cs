using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using BadIdea.Client.Pages;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;

namespace BadIdea.Client.Tests;

/// <summary>The application without a screen: Skia draws and measures, with the Inter font of the client.</summary>
public static class UiSession
{
    private static readonly System.Collections.Concurrent.BlockingCollection<Action> Work = [];
    private static readonly Lazy<Thread> UiThread = new(() =>
    {
        var thread = new Thread(() =>
        {
            BuildAvaloniaApp().SetupWithoutStarting();
            foreach (var work in Work.GetConsumingEnumerable()) work();
        }) { IsBackground = true, Name = "UI" };
        thread.Start();
        return thread;
    });

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .WithInterFont();

    /// <summary>
    /// Runs the test on the one UI thread of the application, one test at a time, and lets that thread work until the
    /// test ends.
    /// </summary>
    public static Task RunAsync(Func<Task> test)
    {
        _ = UiThread.Value;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Work.Add(() =>
        {
            try
            {
                var run = test();
                var end = DateTime.UtcNow.AddMinutes(2);
                while (!run.IsCompleted)
                {
                    if (DateTime.UtcNow > end) throw new TimeoutException("The test did not end in 2 minutes.");
                    Dispatcher.UIThread.RunJobs();
                    Thread.Sleep(5);
                }
                run.GetAwaiter().GetResult();
                done.SetResult();
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        });
        return done.Task;
    }

    /// <summary>Lets the UI thread work until the condition is true.</summary>
    public static async Task WaitForAsync(Func<bool> condition, string what, int seconds = 30)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds);
        while (!condition())
        {
            if (DateTime.UtcNow > end) throw new TimeoutException($"Waited {seconds} s for: {what}");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(25);
        }
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Lays out the window as a screen would before it draws.</summary>
    public static void Settle(Window window)
    {
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    /// <summary>A click with the mouse in the middle of the control.</summary>
    public static void Click(Window window, Control control)
    {
        Settle(window);
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)
            ?? throw new InvalidOperationException("The control is not in the window.");
        window.MouseMove(point, RawInputModifiers.None);
        window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
        Settle(window);
    }

    /// <summary>A main window that is connected to the server, with the laser queue loaded and its first job shown.</summary>
    public static async Task<(MainWindow Window, MainViewModel Model, LaserQueuePage Laser)> OpenAsync(TestServer server, int width = 1400, int height = 860)
    {
        var model = new MainViewModel(new ClientSettings { ServerAddress = server.Address.ToString(), IsSaved = true });
        var window = new MainWindow { DataContext = model, Width = width, Height = height };
        window.Show();
        model.Start();
        model.OpenPage(PageKeys.LaserQueue); // the first screen is the Master Job Queue (BR-SYS-01)
        var laser = (LaserQueuePage)model.GetPage(PageKeys.LaserQueue);
        await WaitForAsync(() => model.IsConnected && laser.Queue.Items.Count > 0 && laser.Job is not null && laser.CutSheetImage.Image is not null,
            "the laser queue with its first job and its image");
        Settle(window);
        return (window, model, laser);
    }
}

/// <summary>
/// A real server with HTTP and SignalR on a free port, and its own database in a temporary folder. It starts and stops
/// on a pool thread: the factory waits for its own tasks, and on the UI thread they would wait for the UI thread.
/// </summary>
public sealed class TestServer : IDisposable
{
    private readonly WebApplicationFactory<global::Program> _factory;
    private readonly string _folder = Directory.CreateTempSubdirectory("badidea-client-test-").FullName;

    /// <param name="settings">More server settings, for example Shop:TimeZone.</param>
    public TestServer(params (string Key, string Value)[] settings)
    {
        _factory = new WebApplicationFactory<global::Program>().WithWebHostBuilder(host =>
        {
            host.UseSetting("Database:Path", Path.Combine(_folder, "test.db"))
                .UseSetting("Seed:DemoStations", "false") // #13: the tests count the jobs of the export and of the laser demo
                .UseSetting("Urls", "http://127.0.0.1:0"); // else "Urls" of appsettings.json (port 5080) wins over UseKestrel(0)
            foreach (var (key, value) in settings) host.UseSetting(key, value);
        });
        _factory.UseKestrel(0); // a free port on the loopback address
        Task.Run(_factory.StartServer).GetAwaiter().GetResult();
        Address = _factory.ClientOptions.BaseAddress;
    }

    public Uri Address { get; }

    /// <summary>The database file of this server, for a test that changes a row without the API.</summary>
    public string DatabasePath => Path.Combine(_folder, "test.db");

    public void Dispose()
    {
        Task.Run(_factory.Dispose).GetAwaiter().GetResult();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_folder, recursive: true);
    }
}
