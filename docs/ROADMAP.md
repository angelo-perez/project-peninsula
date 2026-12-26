# Roadmap

Legend: ✅ done, 🔨 scaffolded, ⬜ not started, 💡 idea to decide on

## Milestone 0: Scaffold

- ✅ Repository, solution, CI, editor settings
- ✅ Core: bridge router, settings store, widget catalog, platform interfaces
- ✅ UI: island state machine (tucked, compact, expanded), Clock widget, mock bridge
- ✅ Windows host: transparent topmost window, tray icon (builds and runs)
- 🔨 Autostart and fullscreen detection (written, not yet checked on a real machine)
- ✅ First run on Windows: transparent rendering confirmed
- 🔨 Input model: click-through glass island, middle-click expand/collapse, outside-click dismiss,
  `Win+Alt+P` hide/show, tray "Hide / Show" (built; awaiting hands-on check)

## Milestone 1: Parity with the product that inspired it

| Widget / feature | Needs | Status |
| --- | --- | --- |
| Clock + world clocks | none | 🔨 clock done, world clocks ⬜ |
| Now Playing | `IMediaSessionService` via `GlobalSystemMediaTransportControlsSessionManager` | 🔨 built (seek, shuffle/repeat, player switcher, cover accent), awaiting hands-on check |
| Focus timer (Pomodoro) | Core timer, `IAlertSound` | 🔨 built (focus/break lengths, chime and island alert, split compact island), awaiting hands-on check; the start/pause shortcut is done (ADR-16); long breaks and toast notifications ⬜ |
| Notes scratchpad (autosave) | local file store | ⬜ |
| Inbox (Windows notifications) | `INotificationFeed` via `UserNotificationListener` | ⬜ |
| Clipboard history | `IClipboardSource` via clipboard format listener (ADR-15) | 🔨 built (text, memory only, off by default, pins, click to paste), awaiting hands-on check; images, search and persistence ⬜ |
| Per-app volume mixer | `IAudioMixerService` via Core Audio (WASAPI sessions) | ⬜ |
| Hide over fullscreen, peek for important items | `IFullscreenMonitor` | 🔨 |
| Start with Windows | `IAutostartService` | 🔨 |
| Developer/AI-assistant widget | to design | ⬜ |
| Settings screen (enable, disable, reorder widgets) | UI | 🔨 built as the last page of the island (tray "Settings..." or the gear dot): widgets on/off and order, applied live; awaiting hands-on check. Startup/fullscreen/visualizer toggles and timer options ⬜ |
| Keyboard shortcuts (hide/show, expand, pages, widgets, timer) with a Shortcuts page and Record | `IHotkeyService`, `IShortcutRecorder` | 🔨 built (ADR-16: refuses combinations Windows and apps use, recorder = short-lived keyboard hook), awaiting hands-on check |
| Installer (Inno Setup, per user) | packaging | ✅ |
| In-app updates from GitHub Releases (opt-in, checksum, signature once signed) | packaging | 🔨 built (ADR-14), awaiting a hands-on update between two real releases |
| Performance budget: under 0.1% CPU idle, under 70 MB memory | measurement script in CI or a doc | ⬜ |

## Milestone 2: Your improvements

Add your own here. Some starting points to react to:

- 💡 Widget plugin system so third parties (or you) can add widgets without touching Core
- 💡 Themes and per-widget layout; light, dark and accent-aware
- 🔨 Placement: drag the island to the top or bottom of any screen, left, middle or right (ADR-17; awaiting hands-on check)
- 💡 Upright pills on the left and right edges
- 💡 One island per display
- 💡 Calendar and next-meeting widget, with a join-meeting button
- 💡 Quick actions and a command palette opened by a global hotkey
- 💡 Notification rules: per-app filters, priority, do-not-disturb schedules
- 💡 Clipboard upgrades: pinned items, search, image support, sensitive-data exclusion
- 💡 Battery, network and system-stats widgets
- 💡 Export/import of settings

## Milestone 3: Porting

- ⬜ Extract any remaining Windows assumptions from Core
- ⬜ macOS host (notch-aware) implementing the platform interfaces
