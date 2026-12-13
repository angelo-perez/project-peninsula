using System.Text.Json;
using Peninsula.Core.Audio;
using Peninsula.Core.Bridge;
using Peninsula.Core.Settings;

namespace Peninsula.Core.Media;

/// <summary>
/// Bridge side of the equalizer bars. The UI asks for the spectrum while it shows bars
/// (<c>media.setSpectrum</c>) and the host streams <c>media.spectrum</c> frames until it is told to stop.
/// </summary>
public static class SpectrumBridge
{
    public const string SetSpectrumChannel = "media.setSpectrum";
    public const string FrameChannel = "media.spectrum";
    public const string StatusChannel = "media.spectrumStatus";

    /// <summary>
    /// Registers <c>media.setSpectrum { active }</c>. It answers <c>{ available }</c>: false means the UI should
    /// animate the bars on its own (the visualizer is off, unsupported, or capture failed). The
    /// <c>audioVisualizer</c> and <c>visualizerSensitivity</c> settings are read each time the UI starts asking, so a
    /// settings change takes effect the next time the pill needs the bars.
    /// </summary>
    public static void Register(BridgeRouter router, SpectrumController controller, ISettingsStore settings)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(settings);

        router.Register(SetSpectrumChannel, async (payload, ct) =>
        {
            var active = ParseActive(payload);
            if (active)
            {
                var current = await settings.LoadAsync(ct).ConfigureAwait(false);
                controller.SetSensitivity(current.VisualizerSensitivity);
                controller.SetEnabled(current.AudioVisualizer);
            }

            controller.SetWanted(active);
            return new { available = controller.Available };
        });
    }

    internal static bool ParseActive(JsonElement? payload)
    {
        if (payload is { ValueKind: JsonValueKind.Object } json
            && json.TryGetProperty("active", out var value)
            && value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return value.GetBoolean();
        }

        throw new ArgumentException("media.setSpectrum requires { active: boolean }.");
    }

    /// <summary>One frame of band levels, rounded to two decimals to keep the message small.</summary>
    public static string CreateFrameEvent(float[] bands)
    {
        ArgumentNullException.ThrowIfNull(bands);
        return BridgeRouter.CreateEvent(FrameChannel, new { bands = bands.Select(level => Math.Round(level, 2)).ToArray() });
    }

    /// <summary>Tells the UI whether real bars are possible any more (for example capture just failed).</summary>
    public static string CreateStatusEvent(bool available) => BridgeRouter.CreateEvent(StatusChannel, new { available });
}
