using Peninsula.Core.Platform;

namespace Peninsula.Core.Input;

public enum ShortcutStatus
{
    /// <summary>No combination is set.</summary>
    Unbound,

    /// <summary>Registered and working.</summary>
    Active,

    /// <summary>Not registered because <see cref="HotkeyPolicy"/> (or a duplicate) says no.</summary>
    Refused,

    /// <summary>Not registered because another app already owns the combination.</summary>
    InUse,
}

/// <summary>What the Shortcuts page shows for one action. <paramref name="Binding"/> is what the user chose, even when it is not active.</summary>
public sealed record ShortcutState(
    string Id,
    string Name,
    string? Binding,
    string? DefaultBinding,
    ShortcutStatus Status,
    string? Message);

/// <summary>The outcome of changing one shortcut. When <paramref name="Ok"/> is false nothing changed.</summary>
public sealed record ShortcutResult(bool Ok, string? Message);

/// <summary>
/// Owns the table "action to key combination". It checks every combination against <see cref="HotkeyPolicy"/> and against
/// the other actions, registers the allowed ones with the platform and reports a status per action. Changing one shortcut
/// registers the new combination before the old one is let go (the platform service keeps the old one if the new one fails),
/// so a rejected change never leaves an action without its working shortcut. Thread-safe.
/// </summary>
public sealed class ShortcutManager : IDisposable
{
    private readonly IHotkeyService _hotkeys;
    private readonly Lock _gate = new();
    private readonly List<Slot> _slots;

    public ShortcutManager(IHotkeyService hotkeys)
    {
        ArgumentNullException.ThrowIfNull(hotkeys);
        _hotkeys = hotkeys;
        _slots = [.. ShortcutCatalog.All.Select((action, index) => new Slot(action, index + 1))];
        _hotkeys.Pressed += OnPressed;
    }

    /// <summary>Raised with the action id when a registered shortcut is pressed, on whichever thread the platform uses.</summary>
    public event EventHandler<string>? ActionTriggered;

    /// <summary>Raised after any status or binding changed.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<ShortcutState> States
    {
        get
        {
            lock (_gate)
            {
                return [.. _slots.Select(slot => new ShortcutState(
                    slot.Action.Id,
                    slot.Action.Name,
                    slot.Wanted?.ToString(),
                    slot.Action.Default?.ToString(),
                    slot.Status,
                    slot.Message))];
            }
        }
    }

    /// <summary>
    /// Brings every shortcut in line with the user's choices: <paramref name="overrides"/> maps an action id to a combination, or
    /// to an empty text for "unbound"; an action without an entry (or with unusable text) has its default.
    /// </summary>
    public void Apply(IReadOnlyDictionary<string, string>? overrides)
    {
        lock (_gate)
        {
            var taken = new Dictionary<HotkeyBinding, string>();
            foreach (var slot in _slots)
            {
                var wanted = Resolve(slot.Action, overrides);
                slot.Wanted = wanted;
                slot.Message = null;

                if (wanted is not { } binding)
                {
                    Release(slot);
                    slot.Status = ShortcutStatus.Unbound;
                    continue;
                }

                var verdict = HotkeyPolicy.Check(binding);
                if (!verdict.Allowed)
                {
                    Release(slot);
                    (slot.Status, slot.Message) = (ShortcutStatus.Refused, verdict.Reason);
                    continue;
                }

                if (taken.TryGetValue(binding, out var owner))
                {
                    Release(slot);
                    (slot.Status, slot.Message) = (ShortcutStatus.Refused, $"{binding} is already used by \"{owner}\".");
                    continue;
                }

                taken[binding] = slot.Action.Name;
                if (slot.Registered == binding)
                {
                    slot.Status = ShortcutStatus.Active;
                }
                else if (_hotkeys.TryRegister(slot.HotkeyId, binding))
                {
                    slot.Registered = binding;
                    slot.Status = ShortcutStatus.Active;
                }
                else
                {
                    Release(slot);
                    (slot.Status, slot.Message) = (ShortcutStatus.InUse, InUseMessage(binding));
                }
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Sets one action to <paramref name="binding"/> (null clears it). Refused combinations, ones another action already uses
    /// and ones another app owns leave everything as it was and say why.
    /// </summary>
    public ShortcutResult Set(string id, HotkeyBinding? binding)
    {
        ShortcutResult result;
        lock (_gate)
        {
            var slot = _slots.Find(candidate => string.Equals(candidate.Action.Id, id, StringComparison.Ordinal));
            if (slot is null)
            {
                return new ShortcutResult(false, "There is no such shortcut.");
            }

            if (binding is not { } wanted)
            {
                Release(slot);
                (slot.Wanted, slot.Status, slot.Message) = (null, ShortcutStatus.Unbound, null);
                result = new ShortcutResult(true, null);
            }
            else
            {
                var verdict = HotkeyPolicy.Check(wanted);
                if (!verdict.Allowed)
                {
                    return new ShortcutResult(false, verdict.Reason);
                }

                var owner = _slots.Find(other => other != slot && other.Status == ShortcutStatus.Active && other.Registered == wanted);
                if (owner is not null)
                {
                    return new ShortcutResult(false, $"{wanted} is already used by \"{owner.Action.Name}\".");
                }

                if (slot.Registered != wanted && !_hotkeys.TryRegister(slot.HotkeyId, wanted))
                {
                    return new ShortcutResult(false, InUseMessage(wanted));
                }

                (slot.Registered, slot.Wanted, slot.Status, slot.Message) = (wanted, wanted, ShortcutStatus.Active, null);
                result = new ShortcutResult(true, null);
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }

    public void Dispose()
    {
        _hotkeys.Pressed -= OnPressed;
        lock (_gate)
        {
            foreach (var slot in _slots)
            {
                Release(slot);
            }
        }
    }

    private static string InUseMessage(HotkeyBinding binding) =>
        $"Another app already uses {binding}. Pick a different combination.";

    private static HotkeyBinding? Resolve(ShortcutAction action, IReadOnlyDictionary<string, string>? overrides)
    {
        if (overrides is not null && overrides.TryGetValue(action.Id, out var text))
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            if (HotkeyBinding.TryParse(text, out var parsed))
            {
                return parsed;
            }
        }

        return action.Default;
    }

    private void Release(Slot slot)
    {
        if (slot.Registered is not null)
        {
            _hotkeys.Unregister(slot.HotkeyId);
            slot.Registered = null;
        }
    }

    private void OnPressed(object? sender, int hotkeyId)
    {
        string? actionId;
        lock (_gate)
        {
            actionId = _slots.Find(slot => slot.HotkeyId == hotkeyId)?.Action.Id;
        }

        if (actionId is not null)
        {
            ActionTriggered?.Invoke(this, actionId);
        }
    }

    private sealed class Slot(ShortcutAction action, int hotkeyId)
    {
        public ShortcutAction Action { get; } = action;

        public int HotkeyId { get; } = hotkeyId;

        public HotkeyBinding? Wanted { get; set; }

        public HotkeyBinding? Registered { get; set; }

        public ShortcutStatus Status { get; set; }

        public string? Message { get; set; }
    }
}
