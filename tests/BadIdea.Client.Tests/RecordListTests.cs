using System.Globalization;
using BadIdea.Client.Records;

namespace BadIdea.Client.Tests;

public class RecordListTests
{
    private record Part(int Id, string Name, int? Count, DateOnly? Due);

    private static readonly Part[] Parts =
    [
        new(1, "Bolt", 10, new(2026, 12, 9)),
        new(2, "Nut", 9, new(2026, 2, 10)),
        new(3, "Washer", null, null),
        new(4, "Bolt cap", 100, new(2025, 12, 31)),
    ];

    private readonly RecordList<Part> _list = new(p => p.Id,
        new("Name", p => p.Name),
        new("Count", p => p.Count),
        new("Due", p => p.Due, p => p.Due?.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture))); // a fixed text: "/" alone is the separator of the culture

    private string _screenFilter = "";

    public RecordListTests()
    {
        _list.Filter = p => p.Name.Contains(_screenFilter);
        _list.ClearingFilters += () => _screenFilter = "";
        _list.Load(Parts);
    }

    private int[] Ids => _list.Items.Select(p => p.Id).ToArray();

    [Theory]
    [InlineData("3", 3)]
    [InlineData(" 2 ", 2)]
    [InlineData("0", 1)]
    [InlineData("-5", 1)]
    [InlineData("99999999999999999999", 4)]
    [InlineData("abc", 1)]
    [InlineData("", 1)]
    public void Typed_position_goes_to_the_nearest_record_or_stays(string typed, int expected)
    {
        Type(typed);
        Assert.Equal((expected, expected.ToString()), (_list.Position, _list.PositionInput));
        Assert.Equal(typed is "abc" or "", _list.Note is not null);
    }

    [Fact]
    public void An_empty_list_has_no_position_and_accepts_all_commands()
    {
        _list.QuickFind = "no such part";
        Type("2");
        Assert.Equal((null, "", "0 found of 4"), (_list.Position, _list.PositionInput, _list.FoundText));
        Assert.False(_list.NextCommand.CanExecute(null) || _list.FirstCommand.CanExecute(null));
        _list.QuickFind = "";
        Assert.Equal(1, _list.Selected!.Id); // the record from before the empty result
    }

    [Fact]
    public void Quick_find_works_with_the_filter_and_show_all_clears_both()
    {
        _screenFilter = "Bolt";
        _list.QuickFind = "12/31"; // a date, as the user sees it
        Assert.Equal([4], Ids);
        Assert.Equal("1 found of 4", _list.FoundText);

        _list.Columns[0].SortCommand.Execute(null);
        _list.ShowAllCommand.Execute(null);
        Assert.Equal(("", "", true), (_list.QuickFind, _screenFilter, _list.IsSorted));
        Assert.Equal("4 found of 4", _list.FoundText);
        Assert.Equal(4, _list.Selected!.Id);

        _list.Reset();
        Assert.Equal([1, 2, 3, 4], Ids);
    }

    [Fact]
    public void Sort_uses_values_and_puts_empty_values_last()
    {
        _list.Columns[1].SortCommand.Execute(null);
        Assert.Equal([2, 1, 4, 3], Ids);
        _list.Columns[1].SortCommand.Execute(null);
        Assert.Equal([4, 1, 2, 3], Ids);
        Assert.Equal("Sorted by Count (descending)", _list.SortText);
        _list.Columns[2].SortCommand.Execute(null);
        Assert.Equal([4, 2, 1, 3], Ids);
        _list.DefaultOrderCommand.Execute(null);
        Assert.Equal([1, 2, 3, 4], Ids);
    }

    [Fact]
    public void An_update_keeps_the_selection_the_sort_and_the_typed_text()
    {
        _list.Columns[1].SortCommand.Execute(null);
        _list.QuickFind = "t";
        _list.Selected = _list.Items.Single(p => p.Id == 1);
        _list.PositionInput = "12";
        var changes = 0;
        _list.SelectionChanged += _ => changes++;

        _list.Load([Parts[0] with { Count = 500 }, Parts[1], Parts[3]]);

        Assert.Equal([2, 4, 1], Ids);
        Assert.Equal((500, 3), (_list.Selected!.Count, _list.Position));
        Assert.Equal(("t", "12", 0), (_list.QuickFind, _list.PositionInput, changes));
    }

    [Fact]
    public void When_an_update_removes_the_selected_record_next_goes_to_the_one_in_its_place()
    {
        Type("2");
        _list.Load(Parts.Where(p => p.Id != 2));
        Assert.Null(_list.Selected);
        _list.NextCommand.Execute(null);
        Assert.Equal(3, _list.Selected!.Id);
    }

    [Fact]
    public void A_list_control_that_loses_its_selection_during_a_change_gets_it_again()
    {
        Type("4");
        var sent = new List<int?>();
        _list.Items.CollectionChanged += (_, _) => _list.Selected = null; // as a list control does
        _list.PropertyChanged += (_, e) => { if (e.PropertyName == "Selected") sent.Add(_list.Selected?.Id); };
        _list.QuickFind = "cap";
        Assert.Equal([null, 4], sent);
    }

    private void Type(string position)
    {
        _list.PositionInput = position;
        _list.GoToPositionCommand.Execute(null);
    }
}
