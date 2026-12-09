using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadIdea.Client.Records;

/// <summary>
/// The state and commands that <see cref="RecordToolbar"/> shows: position, found count, quick find and sort.
/// A screen uses <see cref="RecordList{T}"/>.
/// </summary>
public abstract partial class RecordList : ObservableObject
{
    private bool _settingPositionInput;
    private bool _isTypingPosition;

    /// <summary>The number of records after the filters of the screen and quick find.</summary>
    public abstract int Found { get; }

    /// <summary>The number of records in the full list.</summary>
    public abstract int Total { get; }

    /// <summary>The number of the selected record in the list, from 1. Null when no record is selected.</summary>
    public abstract int? Position { get; }

    public abstract ListColumn? SortColumn { get; }

    public bool HasRecords => Found > 0;
    public bool IsSorted => SortColumn is not null;
    public string PositionOf => $"of {Found}";
    public string FoundText => $"{Found} found of {Total}";

    public string SortText => SortColumn is { } column
        ? $"Sorted by {column.Name}{(column.IsDescending == true ? " (descending)" : "")}"
        : "Default order";

    /// <summary>Searches the text of each column. A record matches when one column contains the full text.</summary>
    [ObservableProperty] public partial string QuickFind { get; set; } = "";

    /// <summary>The text of the position box. It follows the position, but not while the user types in it.</summary>
    [ObservableProperty] public partial string PositionInput { get; set; } = "";

    /// <summary>Tells the user why a typed position was not possible.</summary>
    [ObservableProperty] public partial string? Note { get; set; }

    /// <summary>A screen clears its own filter fields here. Show All and <see cref="Reset"/> raise it.</summary>
    public event Action? ClearingFilters;

    [RelayCommand(CanExecute = nameof(CanGoBack))] private void First() => Select(0);
    [RelayCommand(CanExecute = nameof(CanGoBack))] private void Previous() => Select(PreviousIndex);
    [RelayCommand(CanExecute = nameof(CanGoForward))] private void Next() => Select(NextIndex);
    [RelayCommand(CanExecute = nameof(CanGoForward))] private void Last() => Select(Found - 1);
    [RelayCommand] private void DefaultOrder() => Sort(null);

    private bool CanGoBack => HasRecords && Position != 1;
    private bool CanGoForward => HasRecords && Position != Found;

    /// <summary>Goes to the typed position. A number out of range goes to the nearest record.</summary>
    [RelayCommand]
    private void GoToPosition()
    {
        var typed = PositionInput.Trim();
        CancelPositionInput();
        if (!HasRecords) return;
        if (BigInteger.TryParse(typed, NumberStyles.AllowLeadingSign, CultureInfo.CurrentCulture, out var number))
            Select((int)BigInteger.Clamp(number, 1, Found) - 1);
        else
            Note = $"Type a number from 1 to {Found}.";
    }

    /// <summary>Discards the typed text. The box shows the current position again.</summary>
    [RelayCommand]
    private void CancelPositionInput()
    {
        _isTypingPosition = false;
        Note = null;
        ShowPosition();
    }

    /// <summary>Shows all records: clears quick find and the filters of the screen. The sort stays.</summary>
    [RelayCommand]
    private void ShowAll() => ClearFilters(keepSort: true);

    /// <summary>Show All, and the default order too.</summary>
    public void Reset() => ClearFilters(keepSort: false);

    protected abstract int PreviousIndex { get; }
    protected abstract int NextIndex { get; }
    protected abstract void Select(int index);
    protected abstract void Sort(ListColumn? column);
    protected abstract void ClearFilters(bool keepSort);

    protected void ClearScreenFilters() => ClearingFilters?.Invoke();

    /// <summary>Tells the toolbar that the records, the position or the sort changed.</summary>
    protected void NotifyToolbar()
    {
        foreach (var name in new[] { nameof(Found), nameof(Total), nameof(Position), nameof(SortColumn), nameof(HasRecords),
                     nameof(IsSorted), nameof(PositionOf), nameof(FoundText), nameof(SortText) })
            OnPropertyChanged(name);
        FirstCommand.NotifyCanExecuteChanged();
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        LastCommand.NotifyCanExecuteChanged();
        if (!_isTypingPosition) ShowPosition();
    }

    partial void OnPositionInputChanged(string value)
    {
        if (_settingPositionInput) return;
        _isTypingPosition = true;
        Note = null;
    }

    private void ShowPosition()
    {
        _settingPositionInput = true;
        PositionInput = Position?.ToString() ?? "";
        _settingPositionInput = false;
    }
}

/// <summary>
/// The records of one list screen. The screen gives the full list with <see cref="Load"/>. This class applies the
/// filter of the screen, quick find and the sort, and it keeps the selected record when the list changes.
/// </summary>
public partial class RecordList<T> : RecordList where T : class
{
    private readonly Func<T, object> _key;
    private readonly ListColumn<T>[] _columns;
    private List<T> _all = [];
    private Func<T, bool> _filter = _ => true;
    private ListColumn<T>? _sort;
    private T? _selected;
    private object? _selectedKey; // stays when the record leaves the list, so that the selection returns with the record
    private int _selectedIndex;   // the last known place, for Previous and Next when the record left the list
    private bool _isLoaded;
    private bool _isChanging;
    private bool _controlLostSelection;

    /// <param name="key">Identifies a record, so that a new version of it is still the same record.</param>
    public RecordList(Func<T, object> key, params ListColumn<T>[] columns)
    {
        _key = key;
        _columns = columns;
        foreach (var column in columns) column.SortRequested = Sort;
    }

    /// <summary>The found records, in the order that the user sees.</summary>
    public ObservableCollection<T> Items { get; } = [];

    /// <summary>The user selected a different record, or (null) no record is left after a filter or quick find.</summary>
    public event Action<T?>? SelectionChanged;

    /// <summary>The filter of the screen, for example from its filter fields. Call <see cref="Refilter"/> after a change.</summary>
    public Func<T, bool> Filter { set => _filter = value; }

    /// <summary>The text for a full list that has no records.</summary>
    public string NoRecordsText { get; init; } = "No records.";

    public string? EmptyText => !_isLoaded || HasRecords ? null : Total == 0 ? NoRecordsText : "No records match.";

    /// <summary>For the header buttons, in the order of the constructor.</summary>
    public IReadOnlyList<ListColumn> Columns => _columns;

    public override int Found => Items.Count;
    public override int Total => _all.Count;
    public override int? Position => _selected is null ? null : _selectedIndex + 1;
    public override ListColumn? SortColumn => _sort;

    /// <summary>Two-way for the list control.</summary>
    public T? Selected
    {
        get => _isChanging ? null : _selected;
        set
        {
            // The list control can lose its selection while the records change. That is not an action of the user.
            if (_isChanging) _controlLostSelection = true;
            if (_isChanging || Equals(value, _selected)) return;
            CancelPositionInputCommand.Execute(null);
            SetSelected(value, value is null ? _selectedIndex : Items.IndexOf(value), byUser: true);
        }
    }

    /// <summary>Gives the list its records in the default order. Filters, quick find, sort and typed text stay.</summary>
    /// <param name="isNewList">True if this is a different list and not an update of the same one.</param>
    public void Load(IEnumerable<T> records, bool isNewList = false)
    {
        _all = records.ToList();
        _isLoaded = true;
        Rebuild(selectFirst: isNewList || _selectedKey is null);
    }

    /// <summary>Removes the records, for example when the client goes to a different server.</summary>
    public void Clear()
    {
        _all = [];
        _isLoaded = false;
        _selectedKey = null;
        Rebuild(selectFirst: false);
    }

    public void Refilter() => Rebuild(selectFirst: true);

    protected override int PreviousIndex => Math.Max(_selectedIndex - 1, 0);
    // When the selected record left the list, the next record is now in its place.
    protected override int NextIndex => Math.Min(_selected is null ? _selectedIndex : _selectedIndex + 1, Found - 1);

    protected override void Select(int index) => Selected = Items[index];

    protected override void Sort(ListColumn? column)
    {
        var descending = column is not null && column == _sort && column.IsDescending == false;
        foreach (var other in _columns) other.IsDescending = null;
        _sort = (ListColumn<T>?)column;
        if (_sort is not null) _sort.IsDescending = descending;
        Rebuild(selectFirst: true);
    }

    protected override void ClearFilters(bool keepSort)
    {
        _isChanging = true; // one rebuild at the end, not one for each field
        QuickFind = "";
        ClearScreenFilters();
        _isChanging = false;
        if (keepSort) Rebuild(selectFirst: true);
        else Sort(null);
    }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(QuickFind)) Rebuild(selectFirst: true);
    }

    private void Rebuild(bool selectFirst)
    {
        if (_isChanging) return;
        var find = QuickFind.Trim();
        var rows = _all.Where(_filter)
            .Where(row => find == "" || _columns.Any(c => c.Text(row).Contains(find, StringComparison.CurrentCultureIgnoreCase)));
        var found = (_sort is null ? rows : rows.Order(_sort)).ToList(); // a stable sort: equal values keep the default order

        _isChanging = true;
        _controlLostSelection = false;
        // Change only the rows that are different, so that the list control keeps its scroll position.
        for (var i = 0; i < found.Count; i++)
        {
            if (i == Items.Count) Items.Add(found[i]);
            else if (!found[i].Equals(Items[i])) Items[i] = found[i];
        }
        while (Items.Count > found.Count) Items.RemoveAt(Items.Count - 1);
        // A binding ignores a value that it already sent. Send null first, so that the same record is selected again.
        if (_controlLostSelection) OnPropertyChanged(nameof(Selected));
        _isChanging = false;

        var index = _selectedKey is null ? -1 : found.FindIndex(row => _key(row).Equals(_selectedKey));
        if (index < 0 && selectFirst && found.Count > 0) index = 0;
        SetSelected(index < 0 ? null : found[index], index < 0 ? _selectedIndex : index, byUser: selectFirst);
        OnPropertyChanged(nameof(EmptyText));
    }

    private void SetSelected(T? row, int index, bool byUser)
    {
        var before = _selected is null ? null : _key(_selected);
        _selected = row;
        _selectedIndex = index;
        if (row is not null) _selectedKey = _key(row);
        OnPropertyChanged(nameof(Selected));
        NotifyToolbar();
        // A record that leaves the list through an update is not an action of the user: the screen can still show it.
        if (!Equals(before, row is null ? null : _key(row)) && (byUser || row is not null)) SelectionChanged?.Invoke(row);
    }
}
