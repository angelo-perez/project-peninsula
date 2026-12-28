using System.Text.Json;
using Peninsula.Core.Appearance;
using Peninsula.Core.Bridge;
using Peninsula.Core.Settings;

namespace Peninsula.Core.Tests;

public class AppearanceTests
{
    [Fact]
    public void Settings_without_a_look_have_the_capsule()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("{}", BridgeJson.Options)!.Normalized();

        Assert.Equal(IslandAppearance.Capsule, settings.Appearance.Look);
    }

    [Theory]
    [InlineData("""{ "appearance": null }""")]
    [InlineData("""{ "appearance": { "look": "triangle" } }""")]
    [InlineData("""{ "appearance": { "look": null } }""")]
    public void An_unknown_look_is_repaired(string json)
    {
        var settings = JsonSerializer.Deserialize<AppSettings>(json, BridgeJson.Options)!.Normalized();

        Assert.Equal(IslandAppearance.Capsule, settings.Appearance.Look);
    }

    [Theory]
    [InlineData("""{ "appearance": { "size": "huge" } }""")]
    [InlineData("""{ "appearance": { "size": null } }""")]
    [InlineData("""{ "appearance": { "look": "notch" } }""")]
    public void A_missing_or_unknown_size_is_normal(string json)
    {
        var settings = JsonSerializer.Deserialize<AppSettings>(json, BridgeJson.Options)!.Normalized();

        Assert.Equal(IslandAppearance.Normal, settings.Appearance.Size);
    }

    [Theory]
    [InlineData("small", 0.85)]
    [InlineData("normal", 1)]
    [InlineData("large", 1.2)]
    public void The_size_sets_how_much_the_island_is_scaled(string size, double scale)
    {
        Assert.Equal(scale, new IslandAppearance { Size = size }.Scale());
    }

    [Theory]
    [InlineData("""{ "appearance": { "pill": "tiny" } }""", "full")]
    [InlineData("""{ "appearance": { "pill": null } }""", "full")]
    [InlineData("""{ "appearance": { "look": "notch" } }""", "full")]
    [InlineData("""{ "appearance": { "pill": "mini" } }""", "mini")]
    [InlineData("""{ "appearance": { "pill": "circle" } }""", "circle")]
    [InlineData("""{ "appearance": { "pill": "disc" } }""", "disc")]
    [InlineData("""{ "appearance": { "pill": "wave" } }""", "wave")]
    public void The_pill_is_full_unless_another_layout_is_saved(string json, string pill)
    {
        var settings = JsonSerializer.Deserialize<AppSettings>(json, BridgeJson.Options)!.Normalized();

        Assert.Equal(pill, settings.Appearance.Pill);
    }

    [Theory]
    [InlineData("capsule", false)]
    [InlineData("notch", true)]
    [InlineData("rounded", false)]
    public void Only_the_notch_joins_the_screen_edge(string look, bool joins)
    {
        Assert.Equal(joins, new IslandAppearance { Look = look }.JoinsEdge());
    }

    [Fact]
    public void The_service_reports_only_real_changes()
    {
        var service = new AppearanceService();
        var changes = 0;
        service.Changed += (_, _) => changes++;

        service.Apply(new IslandAppearance());
        service.Apply(null);
        service.Apply(new IslandAppearance { Look = IslandAppearance.Notch });

        Assert.Equal(1, changes);
        Assert.Equal(IslandAppearance.Notch, service.Current.Look);
    }
}
