using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Data;

public enum DatabaseState
{
    /// <summary>The file has no tables. The server makes them and loads the export.</summary>
    New,
    /// <summary>The tables are current, but a load failed before. The server loads the export again.</summary>
    Empty,
    /// <summary>The tables are current and have data.</summary>
    Loaded,
}

/// <summary>The database file was made by a different version of the server. The server does not start.</summary>
public class SchemaMismatchException(string message) : Exception(message);

/// <summary>
/// The demo has no database migrations (see the issue about running the server as a real service). The schema version
/// is in SQLite's user_version. A file with tables and a different version stops the server with the steps to reset
/// the demo data.
/// </summary>
public static class SchemaCheck
{
    /// <summary>Add 1 to this number for each change of the tables, the columns or the indexes.</summary>
    public const int Version = 3;

    public static async Task<DatabaseState> CheckAsync(ShopDb db, string path)
    {
        await db.Database.OpenConnectionAsync();
        try
        {
            var tables = await Scalar(db, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'");
            if (tables == 0) return DatabaseState.New;
            var version = await Scalar(db, "PRAGMA user_version");
            if (version != Version) throw new SchemaMismatchException(ResetText(path, version));
            return await db.OrderStatuses.AnyAsync() ? DatabaseState.Loaded : DatabaseState.Empty;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    public static Task MarkAsync(ShopDb db) =>
        db.Database.ExecuteSqlRawAsync($"PRAGMA user_version = {Version};");

    public static string ResetText(string path, long version) =>
        $"The database {path} has the schema version {version}, but this server needs version {Version}. " +
        "The demo has no database migrations. To reset the demo data: stop the server, delete the database file " +
        $"and the files next to it with the same name and the endings -wal and -shm ({Path.GetFileName(path)}-wal, " +
        $"{Path.GetFileName(path)}-shm), then start the server again. The first start makes a new database and " +
        "loads the FileMaker export again. All changes made in the demo are lost.";

    private static async Task<long> Scalar(ShopDb db, string sql)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }
}
