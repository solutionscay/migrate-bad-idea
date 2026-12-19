using System.Collections.Concurrent;
using BadIdea.Server.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BadIdea.Server.Tests;

/// <summary>
/// A server with its own SQLite file: in a new temporary folder that it deletes at the end, or in the given folder.
/// It keeps the log lines for the test.
/// </summary>
public sealed class TestHost : IDisposable
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly bool _ownsFolder;

    public TestHost(params (string Key, string Value)[] settings) : this(folder: null, settings) { }

    public TestHost(string? folder, params (string Key, string Value)[] settings) : this(folder, configure: null, settings) { }

    /// <param name="configure">More settings for the test server, for example routes that only a test needs.</param>
    public TestHost(string? folder, Action<IWebHostBuilder>? configure, params (string Key, string Value)[] settings)
    {
        _ownsFolder = folder is null;
        Folder = folder ?? Directory.CreateTempSubdirectory("badidea-test-").FullName;
        DatabasePath = Path.Combine(Folder, "test.db");
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseSetting("Database:Path", DatabasePath);
            host.UseSetting("Seed:DemoStations", "false"); // #13: the tests count the jobs of the export and of the laser demo
            foreach (var (key, value) in settings) host.UseSetting(key, value);
            host.ConfigureLogging(logging => logging.AddProvider(new Collector(Log)));
            configure?.Invoke(host);
        });
    }

    public string Folder { get; }
    public string DatabasePath { get; }
    public ConcurrentQueue<string> Log { get; } = new();

    /// <summary>Starts the server on the first call.</summary>
    public HttpClient Http => _http ??= _factory.CreateClient();
    private HttpClient? _http;

    public IServiceProvider Services => _factory.Services;

    /// <summary>For a SignalR client: it reaches the test server without a network.</summary>
    public HttpMessageHandler CreateHandler() => _factory.Server.CreateHandler();

    public T Scoped<T>(Func<ShopDb, T> read) where T : notnull
    {
        using var scope = Services.CreateScope();
        return read(scope.ServiceProvider.GetRequiredService<ShopDb>());
    }

    public async Task WithDbAsync(Func<ShopDb, Task> work)
    {
        using var scope = Services.CreateScope();
        await work(scope.ServiceProvider.GetRequiredService<ShopDb>());
    }

    public void Dispose()
    {
        _http?.Dispose();
        _factory.Dispose();
        SqliteConnection.ClearAllPools();
        if (_ownsFolder) Directory.Delete(Folder, recursive: true);
    }

    /// <summary>The folder of the repository, for the export files that the server does not copy.</summary>
    public static string RepositoryFolder
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "BadIdea.slnx"))) folder = folder.Parent;
            return folder?.FullName ?? throw new DirectoryNotFoundException("BadIdea.slnx not found above the test folder.");
        }
    }

    private sealed class Collector(ConcurrentQueue<string> lines) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new Logger(lines);
        public void Dispose() { }

        private sealed class Logger(ConcurrentQueue<string> lines) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) => lines.Enqueue(formatter(state, exception));
        }
    }
}
