using Peninsula.Core.Input;

namespace Peninsula.Core.Tests;

public sealed class IslandPointerFilterTests
{
    private static readonly ScreenRect Island = new(100, 10, 280, 50);

    private readonly IslandPointerFilter _filter = new();
    private int _toggles;
    private int _dismissals;

    public IslandPointerFilterTests()
    {
        _filter.ToggleRequested += (_, _) => _toggles++;
        _filter.DismissRequested += (_, _) => _dismissals++;
    }

    [Theory]
    [InlineData(PointerButton.Left)]
    [InlineData(PointerButton.Right)]
    [InlineData(PointerButton.Other)]
    public void Non_middle_clicks_on_the_island_pass_through(PointerButton button)
    {
        var swallowed = _filter.OnButtonDown(button, 150, 30, Island);

        Assert.False(swallowed);
        Assert.Equal(0, _toggles);
    }

    [Fact]
    public void Middle_click_on_the_island_is_swallowed_and_toggles()
    {
        var down = _filter.OnButtonDown(PointerButton.Middle, 150, 30, Island);
        var up = _filter.OnButtonUp(PointerButton.Middle, 150, 30);

        Assert.True(down);
        Assert.True(up);
        Assert.Equal(1, _toggles);
    }

    [Fact]
    public void Middle_click_outside_the_island_passes_through()
    {
        var down = _filter.OnButtonDown(PointerButton.Middle, 500, 400, Island);
        var up = _filter.OnButtonUp(PointerButton.Middle, 150, 30);

        Assert.False(down);
        Assert.False(up);
        Assert.Equal(0, _toggles);
    }

    [Fact]
    public void Middle_release_is_swallowed_even_if_the_island_moved_away()
    {
        _filter.OnButtonDown(PointerButton.Middle, 150, 30, Island);

        // Wherever the release lands, it matters that its press was swallowed.
        Assert.True(_filter.OnButtonUp(PointerButton.Middle, 150, 30));
        Assert.False(_filter.OnButtonUp(PointerButton.Middle, 150, 30));
    }

    [Fact]
    public void An_empty_island_never_reacts()
    {
        var hidden = default(ScreenRect);
        _filter.IsInteractive = true;

        var swallowed = _filter.OnButtonDown(PointerButton.Middle, 0, 0, hidden);

        Assert.False(swallowed);
        Assert.Equal(0, _toggles);
    }

    [Theory]
    [InlineData(PointerButton.Left)]
    [InlineData(PointerButton.Right)]
    [InlineData(PointerButton.Middle)]
    public void Click_outside_dismisses_only_while_interactive_and_is_never_swallowed(PointerButton button)
    {
        var whileCompact = _filter.OnButtonDown(button, 500, 400, Island);
        Assert.False(whileCompact);
        Assert.Equal(0, _dismissals);

        _filter.IsInteractive = true;
        var whileExpanded = _filter.OnButtonDown(button, 500, 400, Island);

        Assert.False(whileExpanded);
        Assert.Equal(1, _dismissals);
    }

    [Fact]
    public void Click_inside_an_interactive_island_does_not_dismiss()
    {
        _filter.IsInteractive = true;

        _filter.OnButtonDown(PointerButton.Left, 150, 30, Island);

        Assert.Equal(0, _dismissals);
    }

    [Fact]
    public void The_click_counts_on_release_not_on_the_press()
    {
        _filter.OnButtonDown(PointerButton.Middle, 150, 30, Island);
        Assert.Equal(0, _toggles);

        _filter.OnButtonUp(PointerButton.Middle, 150, 30);
        Assert.Equal(1, _toggles);
    }

    [Theory]
    [InlineData(154, 34, false)] // within the drag distance: still a click
    [InlineData(155, 30, true)]
    [InlineData(150, 25, true)]
    public void Moving_past_the_drag_distance_turns_the_press_into_a_drag(int x, int y, bool drags)
    {
        var events = Record();

        _filter.OnButtonDown(PointerButton.Middle, 150, 30, Island);
        _filter.OnMove(x, y);
        var up = _filter.OnButtonUp(PointerButton.Middle, x, y);

        Assert.True(up);
        Assert.Equal(drags ? 0 : 1, _toggles);
        Assert.Equal(drags ? [$"start 150,30", $"move {x},{y}", $"end {x},{y}"] : [], events);
    }

    [Fact]
    public void A_drag_stays_a_drag_when_the_pointer_comes_back()
    {
        var events = Record();

        _filter.OnButtonDown(PointerButton.Middle, 150, 30, Island);
        _filter.OnMove(400, 300);
        _filter.OnMove(150, 30);
        _filter.OnButtonUp(PointerButton.Middle, 150, 30);

        Assert.Equal(0, _toggles);
        Assert.Equal(["start 150,30", "move 400,300", "move 150,30", "end 150,30"], events);
    }

    [Fact]
    public void Moves_without_a_press_on_the_island_do_nothing()
    {
        var events = Record();

        _filter.OnMove(400, 300);
        _filter.OnButtonDown(PointerButton.Middle, 500, 400, Island);
        _filter.OnMove(600, 500);

        Assert.False(_filter.IsTracking);
        Assert.Empty(events);
    }

    [Fact]
    public void A_new_press_ends_a_drag_whose_release_was_missed()
    {
        var events = Record();
        _filter.OnButtonDown(PointerButton.Middle, 150, 30, Island);
        _filter.OnMove(400, 300);

        var down = _filter.OnButtonDown(PointerButton.Middle, 410, 310, default);
        _filter.OnMove(700, 700);
        var up = _filter.OnButtonUp(PointerButton.Middle, 410, 310);

        Assert.True(down);
        Assert.True(up);
        Assert.Equal(0, _toggles);
        Assert.Equal(["start 150,30", "move 400,300", "end 410,310"], events);
    }

    private List<string> Record()
    {
        var events = new List<string>();
        _filter.DragStarted += (_, at) => events.Add($"start {at.X},{at.Y}");
        _filter.DragMoved += (_, at) => events.Add($"move {at.X},{at.Y}");
        _filter.DragEnded += (_, at) => events.Add($"end {at.X},{at.Y}");
        return events;
    }
}
