using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client.Records;

/// <summary>A column of a record list, as its header button sees it.</summary>
public abstract partial class ListColumn(string name) : ObservableObject
{
    public string Name => name;

    /// <summary>Null when the list is not sorted by this column.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HeaderText), nameof(Arrow))]
    public partial bool? IsDescending { get; set; }

    public string HeaderText => IsDescending switch { null => Name, false => Name + " ▲", true => Name + " ▼" };

    /// <summary>The arrow of the sort direction, or empty. The header shows it apart from the name, so it is never cut off.</summary>
    public string Arrow => IsDescending switch { null => "", false => "▲", true => "▼" };

    internal Action<ListColumn>? SortRequested { get; set; }

    [RelayCommand] private void Sort() => SortRequested?.Invoke(this);
}

/// <param name="value">The value for the sort: a number or a date sorts by value, a text by the alphabet.</param>
/// <param name="text">The text that the user sees. Quick find searches it. The default is the value as text.</param>
public class ListColumn<T>(string name, Func<T, IComparable?> value, Func<T, string?>? text = null) : ListColumn(name), IComparer<T>
{
    public string Text(T row) => (text is null ? value(row)?.ToString() : text(row)) ?? "";

    /// <summary>Compares in the current direction. Empty values are last in both directions.</summary>
    public int Compare(T? x, T? y)
    {
        var (a, b) = (value(x!), value(y!));
        if (a is null || b is null) return (a is null ? 1 : 0) - (b is null ? 1 : 0);
        var order = a is string left && b is string right
            ? string.Compare(left, right, StringComparison.CurrentCultureIgnoreCase)
            : a.CompareTo(b);
        return IsDescending == true ? -order : order;
    }
}
