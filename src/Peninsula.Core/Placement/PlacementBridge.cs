using System.Text.Json;
using Peninsula.Core.Bridge;
using Peninsula.Core.Settings;

namespace Peninsula.Core.Placement;

/// <summary>One screen for the Position page. Width and height are physical pixels.</summary>
public sealed record MonitorDto(string Id, string Name, int Width, int Height, double Scale, bool Primary);

/// <summary>The slot in use, the screen it is on (<paramref name="MonitorId"/>) and the screens to choose from.</summary>
public sealed record PlacementDto(string Edge, string Align, string? MonitorId, IReadOnlyList<MonitorDto> Monitors);

/// <summary>
/// Connects <see cref="PlacementService"/> to the bridge: <c>placement.getState</c> and <c>placement.set</c> from the UI, and
/// the <c>placement.changed</c> event the host posts.
/// </summary>
public static class PlacementBridge
{
    public const string GetStateChannel = "placement.getState";
    public const string SetChannel = "placement.set";
    public const string ChangedChannel = "placement.changed";

    public static void Register(BridgeRouter router, PlacementService placement, ISettingsStore settings)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(placement);
        ArgumentNullException.ThrowIfNull(settings);

        router.Register(GetStateChannel, _ => ToDto(placement));

        router.Register(SetChannel, async (payload, ct) =>
        {
            var next = Read(payload, placement);
            placement.Apply(next);
            var current = await settings.LoadAsync(ct).ConfigureAwait(false);
            await settings.SaveAsync(current with { Placement = placement.Current }, ct).ConfigureAwait(false);
            return ToDto(placement);
        });
    }

    public static PlacementDto ToDto(PlacementService placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        var current = placement.Current;
        var monitors = placement.Monitors;
        return new PlacementDto(
            current.Edge,
            current.Align,
            PlacementCalculator.Resolve(monitors, current.Monitor)?.Id,
            [.. monitors.Select(monitor => new MonitorDto(
                monitor.Id,
                monitor.Name,
                monitor.Bounds.Right - monitor.Bounds.Left,
                monitor.Bounds.Bottom - monitor.Bounds.Top,
                monitor.Scale,
                monitor.IsPrimary))]);
    }

    public static string CreateChangedEvent(PlacementService placement) =>
        BridgeRouter.CreateEvent(ChangedChannel, ToDto(placement));

    /// <summary>A <c>placement.set</c> payload: any of <c>edge</c>, <c>align</c> and <c>monitorId</c>; the rest stays.</summary>
    private static IslandPlacement Read(JsonElement? payload, PlacementService placement)
    {
        if (payload is not { ValueKind: JsonValueKind.Object } json)
        {
            throw new ArgumentException($"{SetChannel} requires an object payload.");
        }

        var next = placement.Current;
        if (Text(json, "edge") is { } edge)
        {
            next = next with { Edge = Known(IslandPlacement.Edges, edge, "edge") };
        }

        if (Text(json, "align") is { } align)
        {
            next = next with { Align = Known(IslandPlacement.Alignments, align, "position") };
        }

        if (Text(json, "monitorId") is { } id)
        {
            var monitor = placement.Monitors.FirstOrDefault(candidate => string.Equals(candidate.Id, id, StringComparison.Ordinal))
                ?? throw new ArgumentException("That screen is not connected.");

            // Choosing the primary screen means "wherever the primary is", so it keeps working when docking swaps it.
            next = next with { Monitor = monitor.IsPrimary ? null : monitor.Id };
        }

        return next;
    }

    private static string? Text(JsonElement json, string name) =>
        json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Known(IReadOnlyList<string> allowed, string value, string what) =>
        allowed.Contains(value, StringComparer.Ordinal) ? value : throw new ArgumentException($"'{value}' is not a known {what}.");
}
