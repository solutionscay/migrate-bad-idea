using System.Text;

namespace BadIdea.Server.Data;

/// <summary>Reads the FileMaker export: quoted fields, "" for a quote, line breaks allowed in a field.</summary>
public static class Csv
{
    public static List<Dictionary<string, string>> Read(string path)
    {
        var rows = Parse(File.ReadAllText(path));
        if (rows.Count == 0) return [];
        var header = rows[0];
        // A row with a different number of fields is a damaged file, not a row to skip: the load stops.
        if (rows.Skip(1).Select((row, i) => (row, number: i + 1)).FirstOrDefault(x => x.row.Count != header.Count) is ({ } bad, var number))
            throw new InvalidDataException($"{Path.GetFileName(path)}: data row {number} has {bad.Count} fields, the header has {header.Count}.");
        return rows.Skip(1)
            .Select(row => header.Zip(row).ToDictionary(x => x.First, x => x.Second))
            .ToList();
    }

    private static List<List<string>> Parse(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c != '"') field.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { row.Add(field.ToString()); field.Clear(); }
            else if (c == '\n')
            {
                row.Add(field.ToString()); field.Clear();
                rows.Add(row); row = [];
            }
            else if (c != '\r') field.Append(c);
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row); }
        return rows;
    }
}
