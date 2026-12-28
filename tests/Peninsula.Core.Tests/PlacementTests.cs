using System.Text.Json;
using Peninsula.Core;
using Peninsula.Core.Bridge;
using Peninsula.Core.Input;
using Peninsula.Core.Placement;
using Peninsula.Core.Platform;
using Peninsula.Core.Settings;

namespace Peninsula.Core.Tests;

public class PlacementCalculatorTests
{
    // A 1920x1080 screen at 100% with a 40px taskbar, and a 4K screen at 150% to its left (negative coordinates).
    private static readonly MonitorInfo Primary =
        new("main", "Display 1", new ScreenRect(0, 0, 1920, 1080), new ScreenRect(0, 0, 1920, 1040), 1, true);

    private static readonly MonitorInfo Left =
        new("left", "Display 2", new ScreenRect(-3840, 0, 0, 2160), new ScreenRect(-3840, 0, 0, 2100), 1.5, false);

    private static IslandPlacement At(string edge, string align) => new() { Edge = edge, Align = align };

    [Theory]
    [InlineData("top", "start", 8, 8)]
    [InlineData("top", "center", 745, 8)]
    [InlineData("top", "end", 1482, 8)]
    [InlineData("bottom", "start", 8, 882)]
    [InlineData("bottom", "center", 745, 882)]
    [InlineData("bottom", "end", 1482, 882)]
    public void Window_goes_flush_into_the_slot_inside_the_work_area(string edge, string align, int x, int y)
    {
        Assert.Equal((x, y), PlacementCalculator.WindowOrigin(Primary, 430, 150, At(edge, align)));
    }

    [Theory]
    [InlineData("top", "start", 8, 0)]
    [InlineData("top", "center", 745, 0)]
    [InlineData("top", "end", 1482, 0)]
    [InlineData("bottom", "start", 8, 890)]
    [InlineData("bottom", "center", 745, 890)]
    [InlineData("bottom", "end", 1482, 890)]
    public void A_joined_island_touches_its_edge_and_keeps_the_side_gap(string edge, string align, int x, int y)
    {
        Assert.Equal((x, y), PlacementCalculator.WindowOrigin(Primary, 430, 150, At(edge, align), flush: true));
    }

    [Theory]
    [InlineData("top", "start", -3828, 12)]
    [InlineData("top", "end", -657, 12)]
    [InlineData("bottom", "center", -2243, 1863)]
    public void Margin_follows_the_screens_scale_and_negative_coordinates_work(string edge, string align, int x, int y)
    {
        // 430x150 DIPs at 150% is 645x225 physical pixels.
        Assert.Equal((x, y), PlacementCalculator.WindowOrigin(Left, 645, 225, At(edge, align)));
    }

    [Theory]
    [InlineData(40, 0, 1920, 1080, 963 - 215, 8)] // taskbar on the left: centred in what is left
    [InlineData(0, 40, 1920, 1080, 745, 48)] // taskbar on top: the island sits below it
    public void A_taskbar_on_another_side_is_respected(int left, int top, int right, int bottom, int x, int y)
    {
        var monitor = Primary with { WorkArea = new ScreenRect(left, top, right, bottom) };
        if (left > 0)
        {
            x = left + ((right - left - 430) / 2);
        }

        Assert.Equal((x, y), PlacementCalculator.WindowOrigin(monitor, 430, 150, At("top", "center")));
    }

    [Theory]
    [InlineData("top", "start", 100, 200)]
    [InlineData("top", "center", 233, 200)]
    [InlineData("top", "end", 366, 200)]
    [InlineData("bottom", "start", 100, 318)]
    [InlineData("bottom", "end", 366, 318)]
    public void Pill_sits_in_the_same_corner_of_the_window_as_the_slot(string edge, string align, int left, int top)
    {
        var window = new ScreenRect(100, 200, 530, 350);

        var pill = PlacementCalculator.PillRect(window, 164, 32, At(edge, align));

        Assert.Equal(new ScreenRect(left, top, left + 164, top + 32), pill);
    }

    [Theory]
    [InlineData("top", "start")]
    [InlineData("top", "center")]
    [InlineData("top", "end")]
    [InlineData("bottom", "start")]
    [InlineData("bottom", "center")]
    [InlineData("bottom", "end")]
    public void Shifting_the_window_keeps_the_pill_where_it_is(string edge, string align)
    {
        var pill = new ScreenRect(700, 400, 965, 448); // wherever a drag left it, with an odd width

        var (x, y) = PlacementCalculator.OriginKeeping(pill, 538, 188, At(edge, align));

        Assert.Equal(pill, PlacementCalculator.PillRect(new ScreenRect(x, y, x + 538, y + 188), 265, 48, At(edge, align)));
    }

    [Fact]
    public void A_missing_screen_falls_back_to_the_primary()
    {
        Assert.Equal(Left, PlacementCalculator.Resolve([Primary, Left], "left"));
        Assert.Equal(Primary, PlacementCalculator.Resolve([Primary, Left], "gone"));
        Assert.Equal(Primary, PlacementCalculator.Resolve([Left, Primary], null));
        Assert.Equal(Left, PlacementCalculator.Resolve([Left], null));
        Assert.Null(PlacementCalculator.Resolve([], null));
    }

    [Theory]
    [InlineData(false, "main", "main", false)]
    [InlineData(true, "main", "main", true)]
    [InlineData(true, "left", "main", false)]
    [InlineData(true, null, "main", true)]
    [InlineData(true, "left", null, true)]
    public void Only_fullscreen_on_the_islands_screen_covers_it(bool active, string? fullscreen, string? island, bool expected)
    {
        Assert.Equal(expected, PlacementCalculator.IsCoveredByFullscreen(active, fullscreen, island));
    }
}

public class IslandPlacementTests
{
    [Fact]
    public void The_default_is_the_top_middle_of_the_primary_screen()
    {
        var placement = new AppSettings().Placement;

        Assert.Equal(("top", "center", (string?)null), (placement.Edge, placement.Align, placement.Monitor));
    }

    [Theory]
    [InlineData("left", "center")] // reserved for the upright pill
    [InlineData("sideways", "middle")]
    public void Unknown_values_are_repaired(string edge, string align)
    {
        var placement = new IslandPlacement { Edge = edge, Align = align, Monitor = "  " }.Normalized();

        Assert.Equal(new IslandPlacement(), placement);
    }

    [Fact]
    public void A_partial_or_broken_settings_file_still_loads()
    {
        var partial = JsonSerializer.Deserialize<AppSettings>("""{"placement":{"edge":"bottom"}}""", BridgeJson.Options)!.Normalized();
        var broken = JsonSerializer.Deserialize<AppSettings>("""{"placement":null}""", BridgeJson.Options)!.Normalized();

        Assert.Equal(("bottom", "center"), (partial.Placement.Edge, partial.Placement.Align));
        Assert.Equal(new IslandPlacement(), broken.Placement);
    }
}

public class PlacementBridgeTests
{
    private sealed class FakeAutostart : IAutostartService
    {
        public bool IsEnabled { get; private set; }

        public void SetEnabled(bool enabled) => IsEnabled = enabled;
    }

    private sealed class MemoryStore : ISettingsStore
    {
        public AppSettings Current { get; set; } = new();

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            Current = settings.Normalized();
            return Task.CompletedTask;
        }
    }

    private sealed class FakeMonitors : IMonitorProvider
    {
        public List<MonitorInfo> Monitors { get; } =
        [
            new("main", "Display 1", new ScreenRect(0, 0, 1920, 1080), new ScreenRect(0, 0, 1920, 1040), 1, true),
            new("side", "Display 2", new ScreenRect(1920, 0, 5760, 2160), new ScreenRect(1920, 0, 5760, 2100), 1.5, false),
        ];

        public IReadOnlyList<MonitorInfo> GetMonitors() => Monitors;
    }

    private static (PeninsulaApp App, MemoryStore Store, FakeMonitors Monitors) Create()
    {
        var store = new MemoryStore();
        var monitors = new FakeMonitors();
        return (new PeninsulaApp(store, new FakeAutostart(), monitors: monitors), store, monitors);
    }

    private static async Task<BridgeMessage> Call(PeninsulaApp app, string channel, string? payloadJson = null)
    {
        var request = payloadJson is null
            ? $$"""{"id":"1","kind":"request","channel":"{{channel}}"}"""
            : $$"""{"id":"1","kind":"request","channel":"{{channel}}","payload":{{payloadJson}}}""";
        var json = await app.Router.HandleAsync(request);
        return JsonSerializer.Deserialize<BridgeMessage>(json!, BridgeJson.Options)!;
    }

    [Fact]
    public async Task State_says_which_side_to_draw_against()
    {
        var (app, _, _) = Create();

        var state = (await Call(app, "placement.getState")).Payload!.Value;

        Assert.Equal("top", state.GetProperty("edge").GetString());
        Assert.Equal("center", state.GetProperty("align").GetString());
    }

    [Fact]
    public async Task A_drop_applies_saves_and_announces()
    {
        var (app, store, _) = Create();
        var changes = 0;
        app.Placement.Changed += (_, _) => changes++;

        await app.DropIslandAsync(new ScreenPoint(5700, 2000));

        Assert.Equal(1, changes);
        Assert.Equal(new IslandPlacement { Edge = "bottom", Align = "end", Monitor = "side" }, store.Current.Placement);
    }

    [Fact]
    public async Task An_unplugged_screen_is_remembered_while_the_primary_stands_in()
    {
        var (app, store, monitors) = Create();
        await app.DropIslandAsync(new ScreenPoint(3000, 0));

        monitors.Monitors.RemoveAt(1);

        Assert.Equal("main", app.Placement.Monitor!.Id);
        Assert.Equal("side", store.Current.Placement.Monitor);
    }

    [Fact]
    public async Task Saving_settings_applies_the_placement()
    {
        var (app, _, _) = Create();

        await Call(app, "settings.update", """{"placement":{"edge":"bottom","align":"start"}}""");

        Assert.Equal(("bottom", "start"), (app.Placement.Current.Edge, app.Placement.Current.Align));
    }
}

public class PlacementDropTests
{
    // The primary screen, and a 4K one at 150% to its left.
    private static readonly MonitorInfo Primary =
        new("main", "Display 1", new ScreenRect(0, 0, 1920, 1080), new ScreenRect(0, 0, 1920, 1040), 1, true);

    private static readonly MonitorInfo Left =
        new("left", "Display 2", new ScreenRect(-3840, 0, 0, 2160), new ScreenRect(-3840, 0, 0, 2100), 1.5, false);

    [Theory]
    [InlineData(0, 0, "top", "start", null)]
    [InlineData(479, 519, "top", "start", null)]
    [InlineData(480, 519, "top", "center", null)]
    [InlineData(1440, 520, "bottom", "center", null)]
    [InlineData(1441, 900, "bottom", "end", null)]
    [InlineData(-3000, 100, "top", "start", "left")]
    [InlineData(-1920, 2000, "bottom", "center", "left")]
    [InlineData(-10, 100, "top", "end", "left")]
    public void A_drop_picks_the_nearest_slot_of_the_screen_under_the_pointer(int x, int y, string edge, string align, string? monitor)
    {
        var placement = PlacementCalculator.Nearest([Primary, Left], new ScreenPoint(x, y));

        Assert.Equal(new IslandPlacement { Edge = edge, Align = align, Monitor = monitor }, placement);
    }

    [Theory]
    [InlineData(2000, -5, "top", "end")] // the mouse hook can report points just past a screen's edge
    [InlineData(500, 1100, "bottom", "center")]
    public void A_point_outside_every_screen_uses_the_closest_one(int x, int y, string edge, string align)
    {
        var placement = PlacementCalculator.Nearest([Primary, Left], new ScreenPoint(x, y));

        Assert.Equal(new IslandPlacement { Edge = edge, Align = align }, placement);
    }

    [Fact]
    public void No_screen_means_no_slot()
    {
        Assert.Null(PlacementCalculator.Nearest([], new ScreenPoint(0, 0)));
    }
}
