using System.Text.Json;
using Peninsula.Core.Bridge;
using Peninsula.Core.Platform;
using Peninsula.Core.Settings;

namespace Peninsula.Core.Input;

/// <summary>One row of the Shortcuts page. Status is <c>unbound</c>, <c>active</c>, <c>refused</c> or <c>inuse</c>.</summary>
public sealed record ShortcutDto(string Id, string Name, string? Binding, string? DefaultBinding, string Status, string? Message);

/// <summary>What the UI receives for the shortcuts. <paramref name="CanRecord"/> is false when the platform has no recorder.</summary>
public sealed record ShortcutsDto(bool CanRecord, IReadOnlyList<ShortcutDto> Items);

/// <summary>
/// Connects <see cref="ShortcutManager"/> to the bridge: <c>shortcuts.getState</c>, <c>shortcuts.set</c>, <c>shortcuts.reset</c>,
/// <c>shortcuts.record</c> and <c>shortcuts.cancelRecord</c> from the UI, and the <c>shortcuts.changed</c> event the host posts.
/// A change is checked and registered first and saved only when it worked, so the file never holds a combination that was refused.
/// </summary>
public static class ShortcutBridge
{
    public const string GetStateChannel = "shortcuts.getState";
    public const string SetChannel = "shortcuts.set";
    public const string ResetChannel = "shortcuts.reset";
    public const string RecordChannel = "shortcuts.record";
    public const string CancelRecordChannel = "shortcuts.cancelRecord";
    public const string ChangedChannel = "shortcuts.changed";

    public static void Register(BridgeRouter router, ShortcutManager shortcuts, IShortcutRecorder recorder, ISettingsStore settings)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(shortcuts);
        ArgumentNullException.ThrowIfNull(recorder);
        ArgumentNullException.ThrowIfNull(settings);

        router.Register(GetStateChannel, _ => ToDto(shortcuts, recorder));

        router.Register(SetChannel, async (payload, ct) =>
        {
            var id = ReadId(payload, SetChannel);
            var binding = ReadBinding(payload);
            await ChangeAsync(shortcuts, settings, id, binding, ct).ConfigureAwait(false);
            return ToDto(shortcuts, recorder);
        });

        router.Register(ResetChannel, async (payload, ct) =>
        {
            var id = ReadId(payload, ResetChannel);
            var action = ShortcutCatalog.Find(id) ?? throw new ArgumentException($"There is no shortcut '{id}'.");
            await ChangeAsync(shortcuts, settings, id, action.Default, ct).ConfigureAwait(false);
            return ToDto(shortcuts, recorder);
        });

        router.Register(RecordChannel, async (_, ct) =>
        {
            var binding = await recorder.RecordAsync(ct).ConfigureAwait(false);
            return new { binding = binding?.ToString() };
        });

        router.Register(CancelRecordChannel, _ =>
        {
            recorder.Cancel();
            return null;
        });
    }

    public static ShortcutsDto ToDto(ShortcutManager shortcuts, IShortcutRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(shortcuts);
        ArgumentNullException.ThrowIfNull(recorder);
        return new ShortcutsDto(
            recorder.IsSupported,
            [.. shortcuts.States.Select(state => new ShortcutDto(
                state.Id,
                state.Name,
                state.Binding,
                state.DefaultBinding,
                state.Status.ToString().ToLowerInvariant(),
                state.Message))]);
    }

    public static string CreateChangedEvent(ShortcutManager shortcuts, IShortcutRecorder recorder) =>
        BridgeRouter.CreateEvent(ChangedChannel, ToDto(shortcuts, recorder));

    private static async Task ChangeAsync(
        ShortcutManager shortcuts, ISettingsStore settings, string id, HotkeyBinding? binding, CancellationToken ct)
    {
        var result = shortcuts.Set(id, binding);
        if (!result.Ok)
        {
            throw new ArgumentException(result.Message ?? "That shortcut cannot be used.");
        }

        var current = await settings.LoadAsync(ct).ConfigureAwait(false);
        await settings.SaveAsync(current with { Shortcuts = WithChange(current.Shortcuts, id, binding) }, ct).ConfigureAwait(false);
    }

    /// <summary>The saved overrides after <paramref name="id"/> was set: only differences from the default are kept.</summary>
    internal static Dictionary<string, string> WithChange(IReadOnlyDictionary<string, string>? overrides, string id, HotkeyBinding? binding)
    {
        var result = new Dictionary<string, string>(overrides ?? new Dictionary<string, string>(), StringComparer.Ordinal);
        var action = ShortcutCatalog.Find(id);
        if (binding == action?.Default)
        {
            result.Remove(id);
        }
        else
        {
            result[id] = binding?.ToString() ?? string.Empty;
        }

        return result;
    }

    private static string ReadId(JsonElement? payload, string channel) =>
        payload is { ValueKind: JsonValueKind.Object } json
        && json.TryGetProperty("id", out var id)
        && id.ValueKind == JsonValueKind.String
        && id.GetString() is { Length: > 0 } text
            ? text
            : throw new ArgumentException($"{channel} requires an object payload with a shortcut id.");

    /// <summary>The <c>binding</c> of a <c>shortcuts.set</c> payload: a combination, or null / empty / missing to clear.</summary>
    private static HotkeyBinding? ReadBinding(JsonElement? payload)
    {
        if (payload is not { ValueKind: JsonValueKind.Object } json
            || !json.TryGetProperty("binding", out var value)
            || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return HotkeyBinding.TryParse(text, out var binding)
            ? binding
            : throw new ArgumentException($"'{text}' is not a shortcut. Use modifiers and a key, for example Win+Alt+K.");
    }
}
