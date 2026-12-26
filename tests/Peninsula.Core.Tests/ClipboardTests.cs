using System.Text.Json;
using Peninsula.Core;
using Peninsula.Core.Bridge;
using Peninsula.Core.Clipboard;
using Peninsula.Core.Platform;
using Peninsula.Core.Settings;

namespace Peninsula.Core.Tests;

public class ClipboardHistoryTests
{
    private static string[] Texts(ClipboardHistory history) => [.. history.Items.Select(item => item.Text)];

    [Fact]
    public void Newest_item_comes_first()
    {
        var history = new ClipboardHistory();
        history.Add("one");
        history.Add("two");

        Assert.Equal(["two", "one"], Texts(history));
    }

    [Fact]
    public void Copying_the_same_text_again_moves_it_to_the_top_instead_of_duplicating()
    {
        var history = new ClipboardHistory();
        history.Add("one");
        history.Add("two");
        var firstId = history.Items[1].Id;

        history.Add("one");

        Assert.Equal(["one", "two"], Texts(history));
        Assert.Equal(firstId, history.Items[0].Id);
    }

    [Fact]
    public void Empty_whitespace_and_oversize_text_is_ignored()
    {
        var history = new ClipboardHistory();

        Assert.False(history.Add(null));
        Assert.False(history.Add(""));
        Assert.False(history.Add("  \r\n\t "));
        Assert.False(history.Add(new string('x', ClipboardHistory.MaxLength + 1)));
        Assert.True(history.Add(new string('x', ClipboardHistory.MaxLength)));
        Assert.Single(history.Items);
    }

    [Fact]
    public void Only_the_newest_items_are_kept()
    {
        var history = new ClipboardHistory();
        for (var i = 0; i < ClipboardHistory.MaxUnpinned + 5; i++)
        {
            history.Add($"item {i}");
        }

        Assert.Equal(ClipboardHistory.MaxUnpinned, history.Items.Count);
        Assert.Equal($"item {ClipboardHistory.MaxUnpinned + 4}", history.Items[0].Text);
        Assert.DoesNotContain("item 0", Texts(history));
    }

    [Fact]
    public void Pinned_items_are_listed_first_and_survive_the_cap_and_clear()
    {
        var history = new ClipboardHistory();
        history.Add("keep me");
        Assert.True(history.SetPinned(history.Items[0].Id, true));
        for (var i = 0; i < ClipboardHistory.MaxUnpinned + 5; i++)
        {
            history.Add($"item {i}");
        }

        Assert.Equal("keep me", history.Items[0].Text);
        Assert.Equal(ClipboardHistory.MaxUnpinned + 1, history.Items.Count);

        history.Clear();

        Assert.Equal(["keep me"], Texts(history));
    }

    [Fact]
    public void Copying_a_pinned_text_again_keeps_it_pinned()
    {
        var history = new ClipboardHistory();
        history.Add("pinned");
        history.SetPinned(history.Items[0].Id, true);

        history.Add("pinned");

        Assert.Single(history.Items);
        Assert.True(history.Items[0].Pinned);
    }

    [Fact]
    public void No_more_than_the_pin_limit_can_be_pinned()
    {
        var history = new ClipboardHistory();
        for (var i = 0; i <= ClipboardHistory.MaxPinned; i++)
        {
            history.Add($"item {i}");
        }

        var ids = history.Items.Select(item => item.Id).ToList();
        for (var i = 0; i < ClipboardHistory.MaxPinned; i++)
        {
            Assert.True(history.SetPinned(ids[i], true));
        }

        Assert.False(history.SetPinned(ids[ClipboardHistory.MaxPinned], true));
        Assert.True(history.SetPinned(ids[0], false));
        Assert.True(history.SetPinned(ids[ClipboardHistory.MaxPinned], true));
    }

    [Fact]
    public void Unknown_ids_change_nothing()
    {
        var history = new ClipboardHistory();
        history.Add("one");

        Assert.False(history.Remove("nope"));
        Assert.False(history.Touch("nope"));
        Assert.False(history.SetPinned("nope", true));
        Assert.False(history.TryGetText("nope", out _));
        Assert.Single(history.Items);
    }

    [Fact]
    public void Touch_moves_an_item_to_the_top_and_stamps_the_time()
    {
        var clock = new ManualTimeProvider();
        var history = new ClipboardHistory(clock);
        history.Add("old");
        clock.Advance(TimeSpan.FromMinutes(5));
        history.Add("new");

        clock.Advance(TimeSpan.FromMinutes(5));
        history.Touch(history.Items[1].Id);

        Assert.Equal(["old", "new"], Texts(history));
        Assert.Equal(clock.GetUtcNow(), history.Items[0].CapturedAt);
    }

    [Fact]
    public void Reset_forgets_pins_too_and_raises_changed()
    {
        var history = new ClipboardHistory();
        history.Add("one");
        history.SetPinned(history.Items[0].Id, true);
        var changes = 0;
        history.Changed += (_, _) => changes++;

        history.Reset();

        Assert.Empty(history.Items);
        Assert.Equal(1, changes);
    }
}

public class ClipboardServiceTests
{
    private sealed class FakeSource : IClipboardSource
    {
        public bool IsSupported { get; set; } = true;

        public bool Watching { get; private set; }

        public List<string> Calls { get; } = [];

        public event EventHandler<string>? TextCopied;

        public void StartWatching()
        {
            Watching = true;
            Calls.Add("start");
        }

        public void StopWatching()
        {
            Watching = false;
            Calls.Add("stop");
        }

        public void SetText(string text) => Calls.Add($"set:{text}");

        public void SendPaste() => Calls.Add("paste");

        public void Copy(string text) => TextCopied?.Invoke(this, text);

        public void Dispose()
        {
        }
    }

    private static (ClipboardService Service, FakeSource Source) Create(bool capturing = true)
    {
        var source = new FakeSource();
        var service = new ClipboardService(source, pasteDelay: TimeSpan.Zero);
        service.SetCapturing(capturing);
        return (service, source);
    }

    [Fact]
    public void Nothing_is_recorded_until_capturing_is_switched_on()
    {
        var (service, source) = Create(capturing: false);

        source.Copy("secret");

        Assert.Empty(service.History.Items);
        Assert.False(source.Watching);

        service.SetCapturing(true);
        source.Copy("hello");

        Assert.True(source.Watching);
        Assert.Equal(["hello"], service.History.Items.Select(item => item.Text));
    }

    [Fact]
    public void Switching_capture_off_stops_watching_and_forgets_everything()
    {
        var (service, source) = Create();
        source.Copy("hello");
        service.History.SetPinned(service.History.Items[0].Id, true);

        service.SetCapturing(false);

        Assert.False(source.Watching);
        Assert.Empty(service.History.Items);
        source.Copy("late"); // a copy that races the switch is ignored
        Assert.Empty(service.History.Items);
    }

    [Fact]
    public void A_platform_that_cannot_watch_the_clipboard_is_never_started()
    {
        var source = new FakeSource { IsSupported = false };
        var service = new ClipboardService(source);

        service.SetCapturing(true);

        Assert.False(source.Watching);
        Assert.False(service.State.Supported);
    }

    [Fact]
    public void Changed_is_raised_when_text_arrives_and_when_capturing_flips()
    {
        var (service, source) = Create(capturing: false);
        var changes = 0;
        service.Changed += (_, _) => changes++;

        service.SetCapturing(true);
        source.Copy("one");
        service.SetCapturing(false);

        Assert.Equal(3, changes); // on, a new item, off (the reset)
    }

    [Fact]
    public async Task Paste_copies_the_item_then_sends_paste_and_moves_it_to_the_top()
    {
        var (service, source) = Create();
        source.Copy("first");
        source.Copy("second");
        var firstId = service.History.Items[1].Id;

        var pasted = await service.PasteAsync(firstId);

        Assert.True(pasted);
        Assert.Equal(["start", "set:first", "paste"], source.Calls);
        Assert.Equal(["first", "second"], service.History.Items.Select(item => item.Text));
    }

    [Fact]
    public void Copy_does_not_send_paste()
    {
        var (service, source) = Create();
        source.Copy("first");

        Assert.True(service.Copy(service.History.Items[0].Id));

        Assert.DoesNotContain("paste", source.Calls);
        Assert.Contains("set:first", source.Calls);
    }

    [Fact]
    public async Task An_unknown_item_is_neither_copied_nor_pasted()
    {
        var (service, source) = Create();

        Assert.False(service.Copy("nope"));
        Assert.False(await service.PasteAsync("nope"));
        Assert.Equal(["start"], source.Calls);
    }
}

public class ClipboardBridgeTests
{
    private sealed class FakeAutostart : IAutostartService
    {
        public bool IsEnabled { get; private set; }

        public void SetEnabled(bool enabled) => IsEnabled = enabled;
    }

    private sealed class MemoryStore : ISettingsStore
    {
        public AppSettings Current { get; private set; } = new();

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            Current = settings;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeSource : IClipboardSource
    {
        public bool IsSupported => true;

        public bool Watching { get; private set; }

        public List<string> Calls { get; } = [];

        public event EventHandler<string>? TextCopied;

        public void StartWatching() => Watching = true;

        public void StopWatching() => Watching = false;

        public void SetText(string text) => Calls.Add($"set:{text}");

        public void SendPaste() => Calls.Add("paste");

        public void Copy(string text) => TextCopied?.Invoke(this, text);

        public void Dispose()
        {
        }
    }

    private static (PeninsulaApp App, FakeSource Source, MemoryStore Store) Create()
    {
        var source = new FakeSource();
        var store = new MemoryStore();
        var app = new PeninsulaApp(store, new FakeAutostart(), clipboard: source);
        return (app, source, store);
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
    public async Task The_catalog_lists_the_clipboard_but_leaves_it_off_by_default()
    {
        var (app, _, _) = Create();

        var response = await Call(app, "widgets.list");

        var ids = response.Payload!.Value.EnumerateArray().Select(w => w.GetProperty("id").GetString()).ToList();
        Assert.Equal(["nowplaying", "pomodoro", "clipboard", "clock"], ids);
        Assert.DoesNotContain("clipboard", new AppSettings().EnabledWidgets);
    }

    [Fact]
    public async Task State_gives_a_short_preview_and_the_full_length()
    {
        var (app, source, _) = Create();
        app.Clipboard.SetCapturing(true);
        source.Copy(new string('a', ClipboardBridge.PreviewLength + 50));

        var response = await Call(app, "clipboard.getState");

        Assert.Null(response.Error);
        var payload = response.Payload!.Value;
        Assert.True(payload.GetProperty("supported").GetBoolean());
        Assert.True(payload.GetProperty("capturing").GetBoolean());
        var item = payload.GetProperty("items").EnumerateArray().Single();
        Assert.Equal(ClipboardBridge.PreviewLength, item.GetProperty("preview").GetString()!.Length);
        Assert.Equal(ClipboardBridge.PreviewLength + 50, item.GetProperty("length").GetInt32());
    }

    [Fact]
    public async Task Paste_writes_the_full_text_not_the_preview()
    {
        var (app, source, _) = Create();
        app.Clipboard.SetCapturing(true);
        var full = new string('b', ClipboardBridge.PreviewLength + 10);
        source.Copy(full);
        var id = app.Clipboard.History.Items[0].Id;

        var response = await Call(app, "clipboard.paste", $$"""{"id":"{{id}}"}""");

        Assert.Null(response.Error);
        Assert.Equal([$"set:{full}", "paste"], source.Calls);
    }

    [Fact]
    public async Task Pin_remove_and_clear_work_through_the_bridge()
    {
        var (app, source, _) = Create();
        app.Clipboard.SetCapturing(true);
        source.Copy("one");
        source.Copy("two");
        var oldest = app.Clipboard.History.Items[1].Id;

        var pinned = await Call(app, "clipboard.pin", $$"""{"id":"{{oldest}}","pinned":true}""");
        Assert.Null(pinned.Error);
        Assert.True(pinned.Payload!.Value.GetProperty("items")[0].GetProperty("pinned").GetBoolean());

        await Call(app, "clipboard.clear");
        Assert.Equal(["one"], app.Clipboard.History.Items.Select(item => item.Text));

        var removed = await Call(app, "clipboard.remove", $$"""{"id":"{{oldest}}"}""");
        Assert.Null(removed.Error);
        Assert.Empty(app.Clipboard.History.Items);
    }

    [Fact]
    public async Task An_unknown_item_or_a_bad_payload_is_an_error()
    {
        var (app, _, _) = Create();

        Assert.NotNull((await Call(app, "clipboard.copy", """{"id":"nope"}""")).Error);
        Assert.NotNull((await Call(app, "clipboard.paste", """{"id":"nope"}""")).Error);
        Assert.NotNull((await Call(app, "clipboard.remove", """{"id":"nope"}""")).Error);
        Assert.NotNull((await Call(app, "clipboard.copy")).Error);
        Assert.NotNull((await Call(app, "clipboard.pin", """{"id":"1"}""")).Error);
    }

    [Fact]
    public async Task Saving_settings_with_the_widget_turns_capture_on_and_without_it_turns_it_off()
    {
        var (app, source, _) = Create();
        Assert.False(source.Watching);

        await Call(app, "settings.update", """{"enabledWidgets":["clipboard","clock"]}""");
        Assert.True(source.Watching);
        source.Copy("hello");
        Assert.Single(app.Clipboard.History.Items);

        await Call(app, "settings.update", """{"enabledWidgets":["clock"]}""");
        Assert.False(source.Watching);
        Assert.Empty(app.Clipboard.History.Items);
    }

    [Fact]
    public void An_older_settings_file_does_not_gain_the_clipboard_widget()
    {
        var migrated = new AppSettings { EnabledWidgets = ["nowplaying", "clock"], SettingsVersion = 3 }.MigratedFrom(3);

        Assert.DoesNotContain("clipboard", migrated.EnabledWidgets);
        var fromVersionTwo = new AppSettings { EnabledWidgets = ["nowplaying", "clock"] }.MigratedFrom(2);
        Assert.DoesNotContain("clipboard", fromVersionTwo.EnabledWidgets);
    }

    [Fact]
    public void ApplyClipboardSetting_follows_the_enabled_widgets()
    {
        var (app, source, _) = Create();

        app.ApplyClipboardSetting(new AppSettings { EnabledWidgets = ["clipboard", "clock"] });
        Assert.True(source.Watching);

        app.ApplyClipboardSetting(new AppSettings { EnabledWidgets = ["clock"] });
        Assert.False(source.Watching);
    }
}
