using System.Reflection;
using System.Text.Json;
using Peninsula.Core.Audio;
using Peninsula.Core.Bridge;
using Peninsula.Core.Clipboard;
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

    /// <param name="media">The platform's media session service; omitted means nothing is ever playing.</param>
    /// <param name="spectrum">The platform's audio spectrum source; omitted means the bars use a plain animation.</param>
    /// <param name="alertSound">Plays the Pomodoro chime; omitted means the timer is silent.</param>
    /// <param name="updatePlatform">Downloads and starts updates; omitted means updates are not supported on this host.</param>
    /// <param name="clipboard">The platform's clipboard; omitted means the Clipboard widget reports it is not supported.</param>
    /// <param name="timeProvider">The clock the Pomodoro timer uses; tests pass a manual one.</param>
    public PeninsulaApp(
        ISettingsStore settingsStore,
        IAutostartService autostart,
        IMediaSessionService? media = null,
        ISpectrumSource? spectrum = null,
        IAlertSound? alertSound = null,
        IUpdatePlatform? updatePlatform = null,
        IClipboardSource? clipboard = null,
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
