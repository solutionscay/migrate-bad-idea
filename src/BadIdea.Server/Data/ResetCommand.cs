using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Data;

/// <summary>
/// The command that resets the demo data: <c>BadIdea.Server reset [--jobs N]</c>. It deletes the database
/// file, loads the FileMaker export and the demo work again, as at the first start, and ends. With <c>--jobs N</c> it
/// then adds generated jobs until the database has N jobs (a large data set). It is a command on the server host and
/// not a button in the client, because each client can reach the server (#13).
/// </summary>
public static class ResetCommand
{
    public const string Name = "reset";

    public static bool IsAsked(string[] args) => args.Length > 0 && args[0] == Name;

    /// <summary>The arguments for the configuration: without the command and its own options, so that settings such as
    /// <c>--Database:Path</c> still work with it.</summary>
    public static string[] ServerArgs(string[] args)
    {
        if (!IsAsked(args)) return args;
        var rest = new List<string>();
        for (var i = 1; i < args.Length; i++)
        {
            if (args[i] == "--jobs") { i++; continue; }
            rest.Add(args[i]);
        }
        return [.. rest];
    }

    /// <returns>The exit code: 0 when the data is new, 2 when the command cannot reset.</returns>
    public static async Task<int> RunAsync(WebApplication app, string[] args)
    {
        var log = app.Logger;
        if (Option(args, "--jobs") is { } text && (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count < 1))
        {
            log.LogCritical("The reset does not start: --jobs needs a number of jobs, for example --jobs 1000.");
            return 2;
        }
        var jobs = Option(args, "--jobs") is { } n ? int.Parse(n, CultureInfo.InvariantCulture) : 0;

        var path = DatabaseLock.DatabasePath(app.Services);
        using var held = DatabaseLock.TryTake(path);
        if (held is null)
        {
            log.LogCritical("The reset does not start: a server uses the database {Path}. Stop the server first.", path);
            return 2;
        }

        log.LogInformation("Reset: the data of {Path} is deleted and loaded again.", path);
        SqliteConnection.ClearAllPools();
        // Also the journal files: a -wal file of the old data must not be applied to the new database.
        foreach (var file in new[] { "", "-wal", "-shm" }.Select(end => path + end)) File.Delete(file);
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDb>();
        await scope.ServiceProvider.GetRequiredService<Seeder>().RunAsync();
        if (jobs > 0)
        {
            var added = await LargeData.AddJobsAsync(db, jobs, scope.ServiceProvider.GetRequiredService<ShopClock>().Today);
            log.LogInformation("Reset: {Added} generated jobs added; the database has {Jobs} jobs.", added, await db.Jobs.CountAsync());
        }
        log.LogInformation("Reset complete. Start the server again.");
        return 0;
    }

    private static string? Option(string[] args, string name)
    {
        var at = Array.IndexOf(args, name);
        return at < 0 ? null : at + 1 < args.Length ? args[at + 1] : "";
    }
}
