namespace BadIdea.Server.Data;

public enum LoadAction
{
    /// <summary>The row is not in the database.</summary>
    Skipped,
    /// <summary>The row is in the database, with a value that the export does not have.</summary>
    Repaired,
    /// <summary>The database has a row that the export does not have, because other rows refer to it.</summary>
    Added,
}

/// <param name="RowId">The FileMaker ROWID of the export row, or the key of an added row.</param>
public record LoadNote(string Table, string RowId, LoadAction Action, string Reason);

/// <summary>What the first start loaded from the export, and each row that it skipped, repaired or added.</summary>
public class LoadReport
{
    private readonly Dictionary<string, int> _exportRows = [];
    private readonly List<LoadNote> _notes = [];

    /// <summary>The number of data rows in each export file that the load read.</summary>
    public IReadOnlyDictionary<string, int> ExportRows => _exportRows;

    public IReadOnlyList<LoadNote> Notes => _notes;

    public void Read(string table, int rows) => _exportRows[table] = rows;

    public void Add(LoadNote note) => _notes.Add(note);

    public int Count(string table, LoadAction action) => _notes.Count(n => n.Table == table && n.Action == action);

    /// <summary>The rows that the table must have after the load: export rows, minus skipped rows, plus added rows.</summary>
    public int ExpectedRows(string table) =>
        _exportRows[table] - Count(table, LoadAction.Skipped) + Count(table, LoadAction.Added);
}
