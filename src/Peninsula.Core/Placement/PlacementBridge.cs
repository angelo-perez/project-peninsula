using Peninsula.Core.Bridge;

namespace Peninsula.Core.Placement;

/// <summary>The side of its window the page draws the pill against.</summary>
public sealed record PlacementDto(string Edge, string Align);

/// <summary>
/// Connects <see cref="PlacementService"/> to the bridge: <c>placement.getState</c> from the UI, and the
/// <c>placement.changed</c> event the host posts. The page never picks the slot: the user drags the island.
/// </summary>
public static class PlacementBridge
{
    public const string GetStateChannel = "placement.getState";
    public const string ChangedChannel = "placement.changed";

    public static void Register(BridgeRouter router, PlacementService placement)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(placement);

        router.Register(GetStateChannel, _ => ToDto(placement));
    }

    public static string CreateChangedEvent(PlacementService placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        return BridgeRouter.CreateEvent(ChangedChannel, ToDto(placement));
    }

    private static PlacementDto ToDto(PlacementService placement) => new(placement.Current.Edge, placement.Current.Align);
}
