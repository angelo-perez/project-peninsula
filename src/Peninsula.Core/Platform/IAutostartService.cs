namespace Peninsula.Core.Platform;

/// <summary>Registers or removes the app from the OS "run at login" list.</summary>
public interface IAutostartService
{
    bool IsEnabled { get; }

    void SetEnabled(bool enabled);
}
