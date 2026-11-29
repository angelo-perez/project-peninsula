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
        var up = _filter.OnButtonUp(PointerButton.Middle);

        Assert.True(down);
        Assert.True(up);
        Assert.Equal(1, _toggles);
    }

    [Fact]
    public void Middle_click_outside_the_island_passes_through()
    {
        var down = _filter.OnButtonDown(PointerButton.Middle, 500, 400, Island);
        var up = _filter.OnButtonUp(PointerButton.Middle);

        Assert.False(down);
        Assert.False(up);
        Assert.Equal(0, _toggles);
    }

    [Fact]
    public void Middle_release_is_swallowed_even_if_the_island_moved_away()
    {
        _filter.OnButtonDown(PointerButton.Middle, 150, 30, Island);

        // The release carries no position: it only matters that its press was swallowed.
        Assert.True(_filter.OnButtonUp(PointerButton.Middle));
        Assert.False(_filter.OnButtonUp(PointerButton.Middle));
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
}
