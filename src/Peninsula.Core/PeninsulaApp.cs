using System.Reflection;
using System.Text.Json;
using Peninsula.Core.Audio;
using Peninsula.Core.Bridge;
using Peninsula.Core.Media;
using Peninsula.Core.Platform;
using Peninsula.Core.Settings;
using Peninsula.Core.Widgets;

namespace Peninsula.Core;

/// <summary>
/// Wires the platform-neutral pieces together: it owns the bridge router and registers every
/// handler that does not need a window. The host adds the window-specific ones (see MainWindow).
/// </summary>
public sealed class PeninsulaApp
{
    /// <param name="media">The platform's media session service; omitted means nothing is ever playing.</param>
    /// <param name="spectrum">The platform's audio spectrum source; omitted means the bars use a plain animation.</param>
    public PeninsulaApp(
        ISettingsStore settingsStore,
        IAutostartService autostart,
        IMediaSessionService? media = null,
        ISpectrumSource? spectrum = null)
    {
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(autostart);

        Media = media ?? new NullMediaSessionService();
        Spectrum = new SpectrumController(spectrum ?? new NullSpectrumSource());
        Router = new BridgeRouter();
        MediaBridge.Register(Router, Media);
        SpectrumBridge.Register(Router, Spectrum, settingsStore);

        Router.Register("app.getInfo", _ => new
        {
            name = "Peninsula",
            version = typeof(PeninsulaApp).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0",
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
            return next;
        });
    }

    public BridgeRouter Router { get; }

    /// <summary>The host listens to <see cref="IMediaSessionService.Changed"/> and posts <c>media.changed</c> events.</summary>
    public IMediaSessionService Media { get; }

    /// <summary>
    /// Decides when the audio spectrum is captured. The host forwards its <see cref="SpectrumController.Frame"/>
    /// and <see cref="SpectrumController.AvailabilityChanged"/> events to the UI, and reports window visibility.
    /// </summary>
    public SpectrumController Spectrum { get; }
}
