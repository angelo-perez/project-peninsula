using Peninsula.Core.Input;

namespace Peninsula.Core.Platform;

/// <summary>One screen, measured in physical pixels of the virtual desktop (a screen left of the primary has negative x).</summary>
/// <param name="Id">Identifies the physical screen across restarts and re-docking.</param>
/// <param name="Name">What the user sees, for example "Display 2".</param>
/// <param name="Bounds">The whole screen.</param>
/// <param name="WorkArea">The screen without the taskbar and other docked bars.</param>
/// <param name="Scale">Display scaling: 1 at 100%, 1.5 at 150%.</param>
public sealed record MonitorInfo(string Id, string Name, ScreenRect Bounds, ScreenRect WorkArea, double Scale, bool IsPrimary);

/// <summary>Lists the screens. Read fresh each time: screens come and go.</summary>
public interface IMonitorProvider
{
    IReadOnlyList<MonitorInfo> GetMonitors();
}
