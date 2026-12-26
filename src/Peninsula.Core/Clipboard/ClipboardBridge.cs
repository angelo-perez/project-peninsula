using System.Text.Json;
using Peninsula.Core.Bridge;

namespace Peninsula.Core.Clipboard;

/// <summary>One row of the Clipboard page. The full text stays in the host; the UI acts on <paramref name="Id"/>.</summary>
public sealed record ClipboardItemDto(string Id, string Preview, int Length, bool Pinned, DateTimeOffset CapturedAt);

/// <summary>What the UI receives for the clipboard.</summary>
public sealed record ClipboardDto(bool Supported, bool Capturing, IReadOnlyList<ClipboardItemDto> Items);

/// <summary>
/// Connects <see cref="ClipboardService"/> to the bridge: <c>clipboard.getState</c>, <c>clipboard.copy</c>,
/// <c>clipboard.paste</c>, <c>clipboard.pin</c>, <c>clipboard.remove</c> and <c>clipboard.clear</c> from the UI, and the
/// <c>clipboard.changed</c> event the host posts.
/// </summary>
public static class ClipboardBridge
{
    public const string GetStateChannel = "clipboard.getState";
    public const string CopyChannel = "clipboard.copy";
    public const string PasteChannel = "clipboard.paste";
    public const string PinChannel = "clipboard.pin";
    public const string RemoveChannel = "clipboard.remove";
    public const string ClearChannel = "clipboard.clear";
    public const string ChangedChannel = "clipboard.changed";

    /// <summary>How much of an item the UI gets to see; the rest only matters when it is pasted.</summary>
    public const int PreviewLength = 200;

    public static void Register(BridgeRouter router, ClipboardService clipboard)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(clipboard);

        router.Register(GetStateChannel, _ => ToDto(clipboard.State));

        router.Register(CopyChannel, payload =>
        {
            var id = ReadId(payload, CopyChannel);
            return clipboard.Copy(id) ? ToDto(clipboard.State) : throw Gone(id);
        });

        router.Register(PasteChannel, async (payload, ct) =>
        {
            var id = ReadId(payload, PasteChannel);
            return await clipboard.PasteAsync(id, ct).ConfigureAwait(false) ? ToDto(clipboard.State) : throw Gone(id);
        });

        router.Register(PinChannel, payload =>
        {
            var id = ReadId(payload, PinChannel);
            var pinned = ReadFlag(payload, "pinned", PinChannel);
            return clipboard.History.SetPinned(id, pinned)
                ? ToDto(clipboard.State)
                : throw new ArgumentException($"Cannot change the pin of item '{id}': it is gone, or {ClipboardHistory.MaxPinned} items are already pinned.");
        });

        router.Register(RemoveChannel, payload =>
        {
            var id = ReadId(payload, RemoveChannel);
            return clipboard.History.Remove(id) ? ToDto(clipboard.State) : throw Gone(id);
        });

        router.Register(ClearChannel, _ =>
        {
            clipboard.History.Clear();
            return ToDto(clipboard.State);
        });
    }

    public static ClipboardDto ToDto(ClipboardState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new ClipboardDto(
            state.Supported,
            state.Capturing,
            [.. state.Items.Select(item => new ClipboardItemDto(
                item.Id,
                item.Text.Length <= PreviewLength ? item.Text : item.Text[..PreviewLength],
                item.Text.Length,
                item.Pinned,
                item.CapturedAt))]);
    }

    public static string CreateChangedEvent(ClipboardState state) => BridgeRouter.CreateEvent(ChangedChannel, ToDto(state));

    private static string ReadId(JsonElement? payload, string channel) =>
        payload is { ValueKind: JsonValueKind.Object } json
        && json.TryGetProperty("id", out var id)
        && id.ValueKind == JsonValueKind.String
        && id.GetString() is { Length: > 0 } text
            ? text
            : throw new ArgumentException($"{channel} requires an object payload with an item id.");

    private static bool ReadFlag(JsonElement? payload, string name, string channel)
    {
        if (payload is { ValueKind: JsonValueKind.Object } json
            && json.TryGetProperty(name, out var flag)
            && flag.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return flag.GetBoolean();
        }

        throw new ArgumentException($"{channel} requires '{name}' to be true or false.");
    }

    private static ArgumentException Gone(string id) => new($"Clipboard item '{id}' is no longer in the history.");
}
