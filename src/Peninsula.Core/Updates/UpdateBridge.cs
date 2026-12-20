using Peninsula.Core.Bridge;

namespace Peninsula.Core.Updates;

/// <summary>
/// Connects <see cref="UpdateService"/> to the bridge: <c>update.getState</c>, <c>update.check</c> and
/// <c>update.install</c> from the UI, and the <c>update.changed</c> event the host posts.
/// </summary>
public static class UpdateBridge
{
    public const string GetStateChannel = "update.getState";
    public const string CheckChannel = "update.check";
    public const string InstallChannel = "update.install";
    public const string ChangedChannel = "update.changed";

    public static void Register(BridgeRouter router, UpdateService updates)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(updates);

        router.Register(GetStateChannel, _ => ToDto(updates.State));

        // Both start the work and answer at once; the UI follows the progress through update.changed.
        router.Register(CheckChannel, payload =>
        {
            _ = updates.CheckAsync();
            return ToDto(updates.State);
        });
        router.Register(InstallChannel, payload =>
        {
            _ = updates.InstallAsync();
            return ToDto(updates.State);
        });
    }

    public static object ToDto(UpdateState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new
        {
            status = state.Status.ToString().ToLowerInvariant(),
            currentVersion = state.CurrentVersion,
            latestVersion = state.LatestVersion,
            notesUrl = state.NotesUrl,
            progress = state.Progress,
            message = state.Message,
            supported = state.Supported,
            verification = state.Verification,
        };
    }

    public static string CreateChangedEvent(UpdateState state) => BridgeRouter.CreateEvent(ChangedChannel, ToDto(state));
}
