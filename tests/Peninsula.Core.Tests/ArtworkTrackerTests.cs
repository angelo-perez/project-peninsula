using Peninsula.Core.Media;
using Xunit;

namespace Peninsula.Core.Tests;

public class ArtworkTrackerTests
{
    private static ArtworkImage Image(byte seed, string? type = "image/jpeg") => new([seed, 2, 3, 4], type);

    [Fact]
    public void A_new_track_takes_the_cover_that_was_read()
    {
        var tracker = new ArtworkTracker();

        Assert.True(tracker.Apply("a|x|one", Image(1)));

        Assert.StartsWith("data:image/jpeg;base64,", tracker.Url);
    }

    [Fact]
    public void The_same_image_again_changes_nothing()
    {
        var tracker = new ArtworkTracker();
        tracker.Apply("a|x|one", Image(1));
        var shown = tracker.Url;

        // A different array with identical bytes: compared by content, not by reference.
        Assert.False(tracker.Apply("a|x|one", Image(1)));

        Assert.Same(shown, tracker.Url);
    }

    [Fact]
    public void A_late_real_cover_replaces_the_placeholder_under_the_same_track()
    {
        var tracker = new ArtworkTracker();
        tracker.Apply("lastwave|skusta|day one", Image(1)); // the placeholder or the previous cover
        var placeholder = tracker.Url;

        var changed = tracker.Apply("lastwave|skusta|day one", Image(2)); // the real cover arrives

        Assert.True(changed);
        Assert.NotEqual(placeholder, tracker.Url);
    }

    [Fact]
    public void A_new_track_without_a_cover_clears_the_old_one()
    {
        var tracker = new ArtworkTracker();
        tracker.Apply("a|x|one", Image(1));

        Assert.True(tracker.Apply("a|x|two", null));

        Assert.Null(tracker.Url);
    }

    [Fact]
    public void A_failed_read_under_the_same_track_keeps_the_cover()
    {
        var tracker = new ArtworkTracker();
        tracker.Apply("a|x|one", Image(1));
        var shown = tracker.Url;

        Assert.False(tracker.Apply("a|x|one", null));

        Assert.Same(shown, tracker.Url);
    }

    [Fact]
    public void A_cover_that_arrives_after_an_empty_first_read_is_shown()
    {
        var tracker = new ArtworkTracker();
        tracker.Apply("a|x|one", null);

        Assert.True(tracker.Apply("a|x|one", Image(5)));

        Assert.NotNull(tracker.Url);
    }

    [Fact]
    public void Nothing_to_clear_is_not_a_change()
    {
        var tracker = new ArtworkTracker();

        Assert.False(tracker.Apply("a|x|one", null));
        Assert.False(tracker.Apply("a|x|two", null));
    }

    [Fact]
    public void The_next_track_may_show_the_same_cover_as_the_last_one()
    {
        // Two songs from one album share a cover: nothing changes, so nothing is resent or flickers.
        var tracker = new ArtworkTracker();
        tracker.Apply("a|x|one", Image(1));

        Assert.False(tracker.Apply("a|x|two", Image(1)));
        Assert.NotNull(tracker.Url);
    }

    [Theory]
    [InlineData(null, "data:image/png;base64,")]
    [InlineData("", "data:image/png;base64,")]
    [InlineData("image/webp", "data:image/webp;base64,")]
    [InlineData("IMAGE/AVIF; charset=x", "data:image/avif;base64,")]
    [InlineData("text/html", "data:image/png;base64,")]
    [InlineData("image/", "data:image/png;base64,")]
    [InlineData("image/x y", "data:image/png;base64,")]
    public void The_data_url_names_the_declared_type_when_the_bytes_are_unknown_and_defaults_to_png(string? type, string prefix)
    {
        Assert.StartsWith(prefix, Image(1, type).ToDataUrl());
        Assert.EndsWith(Convert.ToBase64String([1, 2, 3, 4]), Image(1, type).ToDataUrl());
    }

    [Fact]
    public void A_list_of_types_never_ends_up_in_the_data_url()
    {
        // LastWave reports exactly this for its JPEG covers; the commas broke the data URL.
        var jpeg = new ArtworkImage([0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10], "image/jpeg,image/jpe,image/jpg");

        var url = jpeg.ToDataUrl();

        Assert.StartsWith("data:image/jpeg;base64,", url);
        Assert.Equal(1, url.Count(c => c == ','));
    }

    [Fact]
    public void A_list_of_types_over_unknown_bytes_uses_its_first_entry()
    {
        var unknown = new ArtworkImage([1, 2, 3], "image/avif,image/x-other");

        Assert.Equal("image/avif", unknown.MediaType());
    }

    [Theory]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, "image/png")]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "image/jpeg")]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }, "image/gif")]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x57, 0x45, 0x42, 0x50 }, "image/webp")]
    [InlineData(new byte[] { 0x42, 0x4D, 0, 0 }, "image/bmp")]
    public void The_type_comes_from_the_file_header_even_when_the_player_says_otherwise(byte[] bytes, string expected)
    {
        Assert.Equal(expected, new ArtworkImage(bytes, "application/octet-stream").MediaType());
    }

    [Fact]
    public void The_fingerprint_depends_on_the_bytes_only_and_is_short()
    {
        Assert.Equal(Image(1, "image/png").Fingerprint(), Image(1, "image/jpeg").Fingerprint());
        Assert.NotEqual(Image(1).Fingerprint(), Image(2).Fingerprint());
        Assert.Equal(16, Image(1).Fingerprint().Length);
    }

    [Fact]
    public void Retries_are_increasing_and_end_within_a_few_seconds()
    {
        var delays = ArtworkTracker.RetryDelays;

        Assert.NotEmpty(delays);
        Assert.Equal(delays.OrderBy(d => d), delays);
        Assert.True(delays[^1] <= TimeSpan.FromSeconds(10));
        Assert.True(delays[0] > TimeSpan.Zero);
    }
}
