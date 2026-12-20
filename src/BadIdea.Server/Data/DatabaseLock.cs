using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Data;

/// <summary>
/// One program at a time for each database file: a running server, or the reset command. The program holds an
/// exclusive lock on the file "&lt;database&gt;.lock" next to the database. The system releases the lock when the
/// program ends, also after a crash, so a lock is never left behind.
/// </summary>
public static class DatabaseLock
{
    /// <summary>The path of the database file of this program.</summary>
    public static string DatabasePath(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<ShopDb>().Database.GetDbConnection().DataSource;
    }

    /// <summary>The lock, or null when another program holds it.</summary>
    public static FileStream? TryTake(string databasePath)
    {
        try
        {
            return new FileStream(databasePath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// The server takes the lock before it loads or uses the database, and keeps it until it stops.
    /// </summary>
    /// <returns>False, with a message in the log, when another server or a reset uses the database.</returns>
    public static bool TakeForServer(WebApplication app)
    {
        var path = DatabasePath(app.Services);
        if (TryTake(path) is not { } held)
        {
            app.Logger.LogCritical("The server does not start: another server or a reset uses the database {Path}. "
                + "Run only one server for each database file.", path);
            return false;
        }
        app.Lifetime.ApplicationStopped.Register(held.Dispose);
        return true;
    }
}
