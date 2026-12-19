using BadIdea.Contracts;
using BadIdea.Server.Data;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Api;

/// <summary>Sends <see cref="QueueChanged"/> to all clients after each saved command. Clients send nothing through it.</summary>
public class EventsHub : Hub;

/// <summary>The lists that a command changed. The command adds them; the runner sends one event for each after the commit.</summary>
public class ChangeSet
{
    private readonly List<QueueChanged> _events = [];

    public IReadOnlyList<QueueChanged> Events => _events;

    public void Add(string scope, int? jobId = null, long? taskId = null)
    {
        var change = new QueueChanged(scope, jobId, taskId);
        if (!_events.Contains(change)) _events.Add(change);
    }
}

/// <summary>
/// Runs a command: one transaction that starts with BEGIN IMMEDIATE, the translation of database errors into
/// refusals, and the change events after the commit.
/// BEGIN IMMEDIATE takes the write lock of SQLite before the first read. When two commands arrive together, the
/// second one waits and then reads the result of the first one. That is what plan 05 does with SELECT ... FOR UPDATE.
/// </summary>
public class CommandRunner(ShopDb db, IHubContext<EventsHub> hub)
{
    /// <param name="subject">What the command changes, for the user, for example "job 1018". Used in a stale refusal.</param>
    public async Task<ChangeSet> RunAsync(string subject, Func<ChangeSet, Task> command)
    {
        var changes = new ChangeSet();
        try
        {
            await db.Database.OpenConnectionAsync();
            var connection = (SqliteConnection)db.Database.GetDbConnection();
            await using var sqlite = connection.BeginTransaction(deferred: false); // BEGIN IMMEDIATE
            await using var transaction = await db.Database.UseTransactionAsync(sqlite);
            await command(changes);
            await transaction!.CommitAsync();
        }
        catch (Exception exception) when (exception is RefusedException || Refusals.FromDatabase(exception, subject) is not null)
        {
            db.ChangeTracker.Clear(); // the next read shows the database, not the refused changes
            if (exception is RefusedException) throw;
            throw Refusals.FromDatabase(exception, subject)!;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
        foreach (var change in changes.Events)
            await hub.Clients.All.SendAsync(ApiRoutes.QueueChanged, change);
        return changes;
    }
}
