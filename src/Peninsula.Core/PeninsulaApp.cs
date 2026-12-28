using System.Reflection;
using System.Text.Json;
using Peninsula.Core.Appearance;
using Peninsula.Core.Audio;
using Peninsula.Core.Bridge;
using Peninsula.Core.Clipboard;
using Peninsula.Core.Input;
using Peninsula.Core.Placement;
using Peninsula.Core.Media;
using Peninsula.Core.Platform;
using Peninsula.Core.Pomodoro;
using Peninsula.Core.Settings;
using Peninsula.Core.Updates;
using Peninsula.Core.Widgets;

namespace Peninsula.Core;

/// <summary>
/// Wires the platform-neutral pieces together: it owns the bridge router and registers every
/// handler that does not need a window. The host adds the window-specific ones (see MainWindow).
/// </summary>
public sealed class PeninsulaApp
{
    private const string ClipboardWidgetId = "clipboard";
    private readonly ISettingsStore _settingsStore;

    /// <param name="media">The platform's media session service; omitted means nothing is ever playing.</param>
    /// <param name="spectrum">The platform's audio spectrum source; omitted means the bars use a plain animation.</param>
    /// <param name="alertSound">Plays the Pomodoro chime; omitted means the timer is silent.</param>
    /// <param name="updatePlatform">Downloads and starts updates; omitted means updates are not supported on this host.</param>
    /// <param name="clipboard">The platform's clipboard; omitted means the Clipboard widget reports it is not supported.</param>
    /// <param name="hotkeys">Registers the global shortcuts; omitted means shortcuts are accepted but never pressed.</param>
    /// <param name="shortcutRecorder">Lets the user pick a shortcut by pressing it; omitted means the page cannot record.</param>
    /// <param name="monitors">Lists the screens for placing the island; omitted means there is nothing to choose.</param>
    /// <param name="timeProvider">The clock the Pomodoro timer uses; tests pass a manual one.</param>
    public PeninsulaApp(
        ISettingsStore settingsStore,
        IAutostartService autostart,
        IMediaSessionService? media = null,
        ISpectrumSource? spectrum = null,
        IAlertSound? alertSound = null,
        IUpdatePlatform? updatePlatform = null,
        IClipboardSource? clipboard = null,
        IHotkeyService? hotkeys = null,
        IShortcutRecorder? shortcutRecorder = null,
        IMonitorProvider? monitors = null,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(autostart);

        Media = media ?? new NullMediaSessionService();
        Spectrum = new SpectrumController(spectrum ?? new NullSpectrumSource());
        Pomodoro = new PomodoroTimer(timeProvider);
        var alert = alertSound ?? new NullAlertSound();
        Pomodoro.Completed += (_, completed) =>
        {
            if (Pomodoro.State.Settings.Sound)
            {
                alert.Play(completed.Finished == PomodoroPhase.Focus ? AlertKind.FocusEnded : AlertKind.BreakEnded);
            }
        };

        Router = new BridgeRouter();
        MediaBridge.Register(Router, Media);
        SpectrumBridge.Register(Router, Spectrum, settingsStore);
        PomodoroBridge.Register(Router, Pomodoro, settingsStore);

        var informational = typeof(PeninsulaApp).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var version = AppVersion.TryParse(informational, out var parsed) ? parsed : AppVersion.Dev;
        Updates = new UpdateService(updatePlatform, settingsStore, version, timeProvider: timeProvider);
        UpdateBridge.Register(Router, Updates);

        Clipboard = new ClipboardService(clipboard ?? new NullClipboardSource(), timeProvider);
        ClipboardBridge.Register(Router, Clipboard);

        Shortcuts = new ShortcutManager(hotkeys ?? new NullHotkeyService());
        ShortcutRecorder = shortcutRecorder ?? new NullShortcutRecorder();
        ShortcutBridge.Register(Router, Shortcuts, ShortcutRecorder, settingsStore);
        Shortcuts.ActionTriggered += (_, action) =>
        {
            // Actions that need the window (hide, expand, pages) are carried out by the host; the timer needs nothing from it.
            if (action == ShortcutCatalog.PomodoroToggle)
            {
                _ = TogglePomodoroAsync(settingsStore);
            }
        };

        Placement = new PlacementService(monitors ?? new NullMonitorProvider());
        PlacementBridge.Register(Router, Placement);
        _settingsStore = settingsStore;

        Router.Register("app.getInfo", _ => new
        {
            name = "Peninsula",
            version = informational ?? "0.0.0",
        });

        Router.Register("widgets.list", _ => WidgetCatalog.All);

        Router.Register("settings.get", async (_, ct) =>
        {
            var settings = await settingsStore.LoadAsync(ct).ConfigureAwait(false);
            return settings with { StartWithWindows = autostart.IsEnabled };
        });

        Router.Register("settings.update", async (payload, ct) =>
        {
            if (payload is not { } json)
            {
                throw new ArgumentException("settings.update requires a payload.");
            }

            var next = (json.Deserialize<AppSettings>(BridgeJson.Options)
                        ?? throw new ArgumentException("settings.update payload was not valid settings.")).Normalized();

            autostart.SetEnabled(next.StartWithWindows);
            await settingsStore.SaveAsync(next, ct).ConfigureAwait(false);
            Clipboard.SetCapturing(ClipboardIsEnabled(next));
            Shortcuts.Apply(next.Shortcuts);
            Placement.Apply(next.Placement);
            Appearance.Apply(next.Appearance);
            return next;
        });
    }

    public BridgeRouter Router { get; }

    /// <summary>
    /// Remembers copied text (memory only) while the Clipboard widget is enabled. The host applies the saved setting
    /// with <see cref="ApplyClipboardSetting"/> at startup and forwards <see cref="ClipboardService.Changed"/> to the UI.
    /// </summary>
    public ClipboardService Clipboard { get; }

    /// <summary>Starts or stops recording the clipboard according to whether the widget is enabled in <paramref name="settings"/>.</summary>
    public void ApplyClipboardSetting(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Clipboard.SetCapturing(ClipboardIsEnabled(settings));
    }

    private static bool ClipboardIsEnabled(AppSettings settings) =>
        settings.EnabledWidgets.Contains(ClipboardWidgetId, StringComparer.Ordinal);

    /// <summary>
    /// The global shortcuts. The host calls <see cref="ApplyShortcutSettings"/> at startup, carries out the actions that
    /// need the window when <see cref="ShortcutManager.ActionTriggered"/> fires, and forwards <see cref="ShortcutManager.Changed"/>
    /// to the UI as <c>shortcuts.changed</c>.
    /// </summary>
    public ShortcutManager Shortcuts { get; }

    /// <summary>The recorder the Shortcuts page uses (the host reads <c>IsSupported</c> when it posts <c>shortcuts.changed</c>).</summary>
    public IShortcutRecorder ShortcutRecorder { get; }

    /// <summary>Registers the shortcuts saved in <paramref name="settings"/> (their defaults for anything not saved).</summary>
    public void ApplyShortcutSettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Shortcuts.Apply(settings.Shortcuts);
    }

    /// <summary>
    /// Where the island sits. The host applies the saved slot at startup, moves its window when
    /// <see cref="PlacementService.Changed"/> fires and posts <c>placement.changed</c>.
    /// </summary>
    public PlacementService Placement { get; }

    /// <summary>
    /// How the island looks. The host applies the saved look at startup and moves its window when
    /// <see cref="AppearanceService.Changed"/> fires.
    /// </summary>
    public AppearanceService Appearance { get; } = new();

    /// <summary>
    /// The user let go of the island at <paramref name="point"/> (screen pixels): it goes to the nearest slot, which is saved.
    /// The slot applies before this first awaits, so the host can move its window straight away.
    /// </summary>
    public async Task DropIslandAsync(ScreenPoint point)
    {
        if (PlacementCalculator.Nearest(Placement.Monitors, point) is not { } next)
        {
            return;
        }

        Placement.Apply(next);
        var saved = await _settingsStore.LoadAsync().ConfigureAwait(false);
        await _settingsStore.SaveAsync(saved with { Placement = next }).ConfigureAwait(false);
    }

    /// <summary>Starts the timer, or pauses it while it runs. The saved lengths are applied first, like every timer command does.</summary>
    private async Task TogglePomodoroAsync(ISettingsStore settingsStore)
    {
        var saved = await settingsStore.LoadAsync().ConfigureAwait(false);
        Pomodoro.Configure(saved.Pomodoro);
        if (Pomodoro.State.Status == PomodoroStatus.Running)
        {
            Pomodoro.Pause();
        }
        else
        {
            Pomodoro.Start();
        }
    }

    /// <summary>The host listens to <see cref="IMediaSessionService.Changed"/> and posts <c>media.changed</c> events.</summary>
    public IMediaSessionService Media { get; }

    /// <summary>
    /// Decides when the audio spectrum is captured. The host forwards its <see cref="SpectrumController.Frame"/>
    /// and <see cref="SpectrumController.AvailabilityChanged"/> events to the UI, and reports window visibility.
    /// </summary>
    public SpectrumController Spectrum { get; }

    /// <summary>
    /// The Pomodoro clock. The host forwards its <see cref="PomodoroTimer.Changed"/> and
    /// <see cref="PomodoroTimer.Completed"/> events to the UI; the chime is played here, so it sounds even when
    /// the island is hidden.
    /// </summary>
    public PomodoroTimer Pomodoro { get; }

    /// <summary>
    /// Checks GitHub for a newer release and installs it on request. The host starts it, forwards its
    /// <see cref="UpdateService.Changed"/> event to the UI and shows the island on the Updates page when asked.
    /// </summary>
    public UpdateService Updates { get; }
}
