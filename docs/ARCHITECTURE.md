# Architecture

## Overview

```
┌──────────────────────── Peninsula.App (WPF host, Windows) ───────────────────────┐
│  Borderless, topmost, non-activating window                                      │
│  ┌──────────────────── WebView2 ────────────────────┐                           │
│  │  ui/ (TypeScript): island, widgets               │                           │
│  └───────────────▲───────────────────┬──────────────┘                           │
│                  │ JSON messages     │                                           │
│           BridgeRouter (Core) ◄──────┘                                           │
│                  │                                                               │
│  PeninsulaApp (Core): settings, widget catalog                                   │
│                  │                                                               │
│  Platform interfaces (Core) ──► Peninsula.Platform.Windows (autostart,           │
│                                  fullscreen, later: media, notifications, ...)   │
└──────────────────────────────────────────────────────────────────────────────────┘
```

Rule of thumb: **UI decides how things look, Core decides what the app does, Platform talks to the OS.**
Core never references WPF, WebView2 or Windows types, which keeps it testable and portable.

## Decisions

### ADR-1: C# + WebView2 + TypeScript

The hard parts of this app are a transparent always-on-top overlay, smooth animation, and Windows
notification, media-session and per-app audio APIs. C# has first-class access to the Windows APIs and
the best Windows tooling. A web UI makes fluid island animation and rapid widget development easy.
Go was considered and rejected for the host: its Windows GUI and WinRT story needs heavy bindings.
Electron was rejected for memory use. Tauri/Rust is a credible alternative if cross-platform becomes
the priority, since the UI and bridge protocol would carry over.

### ADR-2: Target .NET 10 (LTS), not .NET 9

.NET 9 is a short-term-support release whose support ended in November 2026. .NET 10 is the current LTS
release (supported until November 2028) and has the same APIs this project needs. If you have a
reason to stay on 9, change `TargetFramework` in the three `.csproj` files and `global.json`.

### ADR-3: Windows first, platform seams for porting

`Peninsula.Core.Platform` declares the OS-facing interfaces (media session, notification feed,
clipboard history, audio mixer, autostart, fullscreen monitor). A future macOS host would supply its
own implementations and window code and reuse Core and the whole `ui/` folder.

### ADR-4: Message bridge between host and UI

All communication is JSON over the WebView2 message channel, with three message kinds: `request`
(UI to host), `response` (host to UI) and `event` (host to UI, unsolicited). The wire format is
defined in `BridgeMessage.cs` and mirrored in `ui/src/bridge.ts`. Channels so far:

| Channel | Direction | Purpose |
| --- | --- | --- |
| `app.getInfo` | request | App name and version |
| `widgets.list` | request | Widgets the host knows about |
| `settings.get` / `settings.update` | request | Read and write user settings |
| `host.openSettings` | event | The tray's "Settings...": the island expands and lands on its Settings page |
| `host.openUpdates` | event | The tray's "Check for updates...": the island expands and lands on its Updates page |
| `host.openTour` | event | The tray's "Show tour": the welcome tour starts over on the closed pill (ADR-19) |
| `host.islandDropped` | event | The user let go of a drag (ADR-17), whether or not the slot changed |
| `host.visibilityChanged` | event | `{ visible }`: the whole island was hidden or shown again |
| `host.openPage` | event | `{ id }`: a shortcut asked for a widget's page; the island expands onto it (or goes there) |
| `host.pageRequested` | event | `{ delta }` (1 or -1): a shortcut asked to turn the page; a closed island opens first |
| `shortcuts.getState` | request | `{ canRecord, items: [{ id, name, binding, defaultBinding, status, message }] }` (status `unbound`/`active`/`refused`/`inuse`) |
| `shortcuts.set` / `shortcuts.reset` | request | `{ id, binding }` (null clears) / `{ id }` (back to the default); answer with the new state, or an error whose text is the reason it was refused |
| `shortcuts.record` / `shortcuts.cancelRecord` | request | Listen for the next key combination: answers `{ binding }` (none when cancelled or timed out); cancel ends a recording |
| `shortcuts.changed` | event | A shortcut changed or stopped working (same shape as `shortcuts.getState`) |
| `update.getState` | request | `{ status, currentVersion, latestVersion, notesUrl, progress, message, supported, verification }` (status `idle`/`checking`/`available`/`downloading`/`installing`/`error`) |
| `update.check` / `update.install` | request | Start a check now, or download, verify and install the available release; both answer with the state at once |
| `update.changed` | event | The update state changed (same shape as `update.getState`) |
| `island.setSize` | request | Resize the native window to fit the island |
| `island.setInteractive` | request | `{ interactive }`: accept real clicks (expanded) or be click-through (compact, tucked) |
| `media.getState` | request | Current track (no payload when nothing is playing) |
| `media.playPause` / `media.next` / `media.previous` | request | Transport controls for the active media session |
| `media.seek` | request | `{ positionSeconds }`: jump to a position (ignored when the source cannot seek) |
| `media.toggleShuffle` / `media.cycleRepeat` | request | Flip shuffle; step repeat none, all, one (ignored when unsupported) |
| `media.selectSession` | request | `{ sessionId }`: follow that player; a null or missing id goes back to following Windows |
| `media.setSpectrum` | request | `{ active }`: start or stop the audio spectrum; answers `{ available }` (false: animate the bars without audio) |
| `media.changed` | event | Playback changed: new track, play/pause, seek. Same shape as `media.getState` |
| `media.spectrum` | event | `{ bands }`: 5 levels from 0 to 1 (bass first), about 30 per second, only while the UI asked for them |
| `media.spectrumStatus` | event | `{ available }`: real bars became possible or impossible (for example capture failed) |
| `pomodoro.getState` | request | The timer: `{ phase, status, durationSeconds, remainingSeconds, completedFocusSessions, settings }` (phase `focus`/`break`, status `idle`/`running`/`paused`) |
| `pomodoro.start` / `pause` / `reset` / `skip` | request | Drive the timer; each answers with the new state |
| `pomodoro.configure` | request | `{ workMinutes, breakMinutes, autoStartNext, sound }` (any subset): clamp, save to settings, apply |
| `pomodoro.changed` | event | The timer changed; same shape as `pomodoro.getState` |
| `pomodoro.completed` | event | `{ finished, next, autoStarted }`: a period ran out (arrives just before the `changed` that follows it) |
| `clipboard.getState` | request | `{ supported, capturing, items: [{ id, preview, length, pinned, capturedAt }] }`, pinned first then newest first; `preview` is the first 200 characters, the full text stays in the host |
| `clipboard.copy` / `clipboard.paste` | request | `{ id }`: put the item on the clipboard; `paste` also sends Ctrl+V to the app with the focus. Both move it to the top and answer with the new state |
| `clipboard.pin` | request | `{ id, pinned }`: pin or unpin (at most 10 pins) |
| `clipboard.remove` / `clipboard.clear` | request | `{ id }`: drop one item; `clear` drops everything that is not pinned |
| `clipboard.changed` | event | The history or the capturing state changed (same shape as `clipboard.getState`) |
| `host.fullscreenChanged` | event | A fullscreen app started or stopped on the island's screen |
| `placement.getState` | request | `{ edge, align }`: the side of its window the page draws the pill against (ADR-17) |
| `placement.changed` | event | The island moved to another slot, or the screens changed (same shape as `placement.getState`) |
| `host.toggleRequested` | event | The user middle-clicked the island: expand or collapse |
| `host.dismissRequested` | event | The user clicked elsewhere while expanded, or the island was hidden: collapse |

When the UI runs outside WebView2 it uses a mock bridge, so UI work does not need the host.

### ADR-5: Window sizing

The window is click-through (`WS_EX_TRANSPARENT`) except while expanded, so neither the pill nor the
transparent pixels around it block the app behind. The UI asks for this with `island.setInteractive`.

Because of that the window does not need to follow the pill. Resizing a transparent window while the
page animates made the pill flicker (the WebView repaints a frame after the window), so the host sizes
the window once, to the largest `island.setSize` it has seen (the UI announces the expanded size first
at startup), and never shrinks it. `island.setSize` therefore means "the pill is now this size": the host
uses it to compute the pill rectangle for middle-click hit testing (against the side of the window its slot faces, ADR-17).
The animation is pure CSS inside a fixed window.

### ADR-7: Input model (middle click, never hover)

An island that reacts to hover or catches clicks gets in the way: it covers browser tabs and
toolbars until you close it. So the island is click-through and only a deliberate gesture opens it.

- **Middle click on the island** expands or collapses it; **middle drag** moves it (ADR-17). A global low-level mouse hook
  (`WindowsMouseHook`, `WH_MOUSE_LL`) sees the click even though the window is click-through, swallows
  it (the app behind never receives it) and raises `host.toggleRequested`. All other clicks, single or
  double, left or right, pass through untouched.
  A press that moves further than the Windows drag distance is a drag, so the click is only known on release; mouse moves
  are read only while the button is held on the island, and are never swallowed.
- **While expanded**, the window accepts real clicks. A click anywhere else raises
  `host.dismissRequested` and still reaches its target.
- **Rejected:** hover (blocks content, and WebView2 loses `mouseenter`/`mouseleave` on a non-activating
  window), double left click (the first click would leak to the app behind), double right click (the
  first click would open that app's context menu).
- The click decisions live in Core (`IslandPointerFilter`, unit tested); the hook only supplies
  coordinates and swallows when told to.
- **Keyboard shortcuts:** hide/show (`Win+Alt+P`) is one of several global shortcuts, registered with
  `RegisterHotKey` on `WindowsHotkeyService`'s message-loop thread; see ADR-16. If another app owns one, a tray balloon
  says so and the tray menu item "Hide / Show island" still works.

### ADR-8: Now Playing via the system media transport controls

The widget does not talk to Spotify, browsers or players one by one. Windows already aggregates them as media
sessions (`GlobalSystemMediaTransportControlsSessionManager`), and `WindowsMediaSessionService` follows the
session Windows calls current. Core owns the shape (`MediaState`, `MediaBridge`) and Windows only fills it in.

- SMTC raises several events per change on thread-pool threads, so they are coalesced into one refresh (80 ms).
- Position is a snapshot at `LastUpdatedTime`; the service advances it to now, and the UI keeps counting with a
  timer that only runs while playing. No polling in the host.
- Cover art is sent as a `data:` URL (capped at 1.5 MB). It stays on the machine. Players publish the title first
  and the real cover a moment later (or a placeholder first), so reading it once when the title changes kept the
  previous track's art or a placeholder, and the accent (taken from the cover) stayed grey. `ArtworkTracker` (Core)
  is now fed every read and replaces the cover whenever the image really changes, even under the same track
  (compared by a SHA-256 fingerprint). The Windows service reads the thumbnail again on every
  `MediaPropertiesChanged` (not on the frequent playback and timeline events) and after each track change at
  0.4, 1.2, 3 and 6 seconds (`ArtworkTracker.RetryDelays`). With `PENINSULA_DEBUG_MEDIA=1` it appends one line per
  read (player, track, size, type, fingerprint, delay; never the image) to `%TEMP%\peninsula-media.log` to see how
  a player publishes covers. The image type in the `data:` URL comes from the file's own header bytes
  (`ArtworkImage.MediaType`), because players report it badly: LastWave says `image/jpeg,image/jpe,image/jpg`, and
  the commas ended the URL's header so the page could not decode the picture (no disc image, grey accent). If a player only ever returns an icon, the next step is a placeholder heuristic (tiny
  image or the same image for several tracks) so the disc shows the note icon instead.
- Without a platform service Core uses `NullMediaSessionService`, so the channels always answer.
- **Seek, shuffle, repeat.** `MediaState` says what the source supports (`CanSeek`, `Shuffle` and `Repeat` are
  null when absent), and the UI only draws controls for those. Seeking is a draggable, keyboard-accessible
  slider; seek, shuffle and repeat answer instantly in the UI and the host's `media.changed` confirms them.
- **Several players.** `Sessions` lists every player Windows knows (once per app). By default we follow the
  session Windows calls current; `SelectSessionAsync` pins another one, and the pin releases itself when that
  player closes. In the expanded view the app name becomes a switcher when more than one player is open.
- **Accent colour.** The UI reads a dominant colour from the cover art once per cover (a 24x24 canvas sample,
  `accent.ts`) and tints the ring, equalizer, progress bar and play button with it. Grey, black or white art
  gives no accent, so the island stays white. Nothing about it leaves the page.

### ADR-9: The compact pill belongs to whichever widget has something to show

The compact island used to be hard-wired to the first widget (the clock). Now a widget can claim it while
it is active: `Widget.compact = { priority, size, observe }`, and the island picks the highest-priority
active widget (`pickCompact`), falling back to the first widget. Now Playing claims it (priority 10, a
208x38 player pill: spinning disc with a progress ring, scrolling title, equalizer) while a session is
playing, or paused for less than two minutes; after that the clock pill returns.

- The pill grows and shrinks between owners with the normal CSS transition; the old view fades out first and
  giving the pill back waits one second so a flapping source (browser tabs) does not make it jump.
- Both Now Playing views read one shared `MediaStore` (`ui/src/widgets/mediaStore.ts`), so the host is asked
  once and the compact and expanded views always agree. It also wakes listeners when a pause "expires".
- The host window is unchanged (ADR-5): `island.setSize` reports the pill size, whichever widget owns it.
- Animations are CSS only (transform/opacity), paused while the island is expanded or tucked, and switched
  off by `prefers-reduced-motion` (the title falls back to an ellipsis).
- In the browser mock, `__peninsulaMock.emit('media.changed', {...})` simulates playback for design work.

### ADR-10: Audio-reactive visualizer

The visualizer in the player pill follows the real audio, not a timer. It is a 30x30 circle that mirrors the round
disc on the other side of the pill, drawn on a `<canvas>` by `ui/src/widgets/visualizer.ts`.

- **Six looks, one renderer.** Each look (`framed` default, `sunburst`, `segments`, `breathing`, `blob`, `dots`) is a
  pure function from the five band levels to a short list of shapes (lines, arcs, rings, discs, a closed blob);
  one painter draws them. Bands are mirrored about the vertical axis (`interpLevel`: bass at the top), so every
  look is symmetrical. The geometry is unit tested, including that nothing leaves the square.
- **Frame loop.** A rAF loop (about 30 fps) smooths the displayed levels toward the target (`smoothLevels`: fast
  attack, slow release, frame-rate independent) and stops once they settle, so a paused or hidden pill costs nothing.
  Modes: live (host bands), sim (`simLevels`, when audio is unavailable), still (reduced motion), flat (resting).
- **Choice.** Setting `visualizerStyle` (`VisualizerStyles` in Core validates it, unknown falls back to `framed`; no
  settings version bump because a missing key means the default). The page keeps it in `VisualizerStyleStore`
  and saves with `patchSettings` (`settingsWriter.ts`), a per-bridge serialized read-modify-write shared with the
  compact pins. A waveform button in the gutter of the expanded Now Playing view opens a strip of six live
  previews over the title and controls. The previews use `simLevels`, never the capture (below).

```
 WASAPI loopback (default output) -> mono ring buffer -> every ~33 ms: 2048-sample Hann FFT
   -> 5 log bands (60 Hz-14 kHz, +3 dB per band tilt) -> dB to 0..1 -> per-band auto gain + contrast
   -> attack/release smoothing (20 ms up, 100 ms down) -> `media.spectrum { bands }` -> canvas visualizer
   (only fills in between frames: 20 ms up, 70 ms down)
```

- **Split.** Core owns the maths and the rules (`SpectrumAnalyzer`, `BandSmoother`, `SpectrumController`,
  `SpectrumBridge`, all unit tested); `WindowsSpectrumSource` only supplies samples via NAudio (`NAudio.Wasapi`,
  MIT, pinned in `Directory.Packages.props`, referenced from the Windows project only).
- **Capture runs only while it is useful.** `SpectrumController` starts the source only while the UI asks for it
  (`media.setSpectrum`), the island window is visible, and `audioVisualizer` is on. The UI asks only while the
  compact player pill is on screen and something is playing (compact views get a `Visibility` hook from the
  island), so expanding, tucking, hiding or pausing releases the audio device. The controller calls the source
  outside its frame lock, because stopping the source may wait for its capture thread.
- **Auto gain.** A fixed loudness range leaves quiet tracks nearly still and pins loud, compressed ones at the
  top, so `BandAutoGain` scales each band against its own recent peak (it rises at once, falls with a 4 s time
  constant). A minimum reference (0.3) caps the lift at about 3.3x so silence and hiss are not blown up into
  movement. Peak scaling alone left most of the music at 70 to 90 percent of the bar, so the visualizer looked
  barely responsive; a contrast curve (scaled level squared) keeps steady signals and peaks at full height but
  lets the body of the music fall away, so beats show. Smoothing is split in two: the host's is short and the page's
  only interpolates between frames, because stacking two long ones made the look lag. The reference and smoothing
  numbers are single constants, easy to retune by ear. The contrast is the user's `visualizerSensitivity`
  (0.5 to 2, default 1, clamped in `AppSettings.Normalized`), mapped by `VisualizerSensitivity.ContrastFor` to an
  exponent of 1 to 4; `SpectrumBridge` reads it with `audioVisualizer` when the pill starts asking, and
  `ISpectrumSource.SetContrast` (a default no-op) passes it to the source, where it applies at once. The page has a
  slider for it in the style picker (`VisualizerStyleStore.setSensitivity`: applies while dragging, saves on release);
  capture is not running while the island is expanded, so the previews bend their made-up levels by the same
  amount and the real audio picks the value up the next time the compact pill listens.
- **Silence and devices.** WASAPI sends no packets in silence, so a timer, not the packets, drives the output and
  the bars fall to zero. A change of the default output device restarts capture; repeated failures raise
  `Failed`, the controller reports `available: false`, and the UI falls back to a plain CSS animation so
  "playing" is still visible. Once everything has settled at zero only an occasional frame is sent.
- **Privacy.** Loopback needs no microphone permission; samples are analysed in memory and dropped, never
  stored or sent. It hears the whole output (not only the tracked player). The `audioVisualizer` setting
  (default on) turns it off, and the README privacy section says so.
- **Possible later:** per-app capture with Windows process loopback, to follow only the tracked player.

### ADR-11: The Pomodoro clock lives in the host

A timer in the page would be throttled when the WebView is hidden (`Win+Alt+P`, or Chromium's background timer
limits after a few minutes) and web audio has autoplay limits, so the alert could come late or silent. Core
owns the clock instead.

- `PomodoroTimer` (Core, unit tested with a manual `TimeProvider`) is a small state machine: phase focus or
  break, status idle, running or paused. It uses the wall clock, so a period that ends while the machine sleeps
  is finished on wake. When a period ends it raises `Completed`, then moves to the other phase: idle, waiting
  for Start, or running at once with `pomodoro.autoStartNext`. Skip and Reset never raise `Completed`.
- `PomodoroBridge` re-reads `settings.json` before each command (as `media.setSpectrum` does), so hand edits
  apply; `pomodoro.configure` clamps (focus 1 to 180 min, break 1 to 60), saves and applies. A running period
  keeps its length; new lengths apply from the next one.
- **The chime is played by the host**, not the page. `IAlertSound` (Core) has a Windows implementation that
  synthesises a few soft bell notes (rising for "break time", falling for "back to focus") and plays them through
  the default output in shared mode with NAudio, which is already a dependency. No sound files, no licensing; it
  never throws, so without an output device only the visual alert shows. It sounds even when the island is hidden.
- The UI mirrors the timer in `PomodoroStore` and counts down locally between events; the host stays the truth.
- Timer state is not saved across restarts; the lengths and switches are (`settings.pomodoro`).
- **Settings migration.** `settingsVersion` was added with this widget. A file without one is version 1, and on
  load `MigratedFrom(1)` appends the widgets introduced later (`WidgetDescriptor.Since`) once, so existing
  installs get the timer without editing `settings.json`. Removing it afterwards sticks.

### ADR-12: A split compact island, and choosing what it shows

With Now Playing and the timer both active, one pill would be crowded, so the compact island can show two:
the player pill and a small "satellite" pill beside it (80x38: ring and time), in the manner of the iPhone's
island. Setting `compactWidgets` (default `nowplaying`, `pomodoro`) says which widgets may claim the compact
pill; the expanded island has a small pin in the margin beside each widget to flip it.

- `pickCompactLayout` (`registry.ts`, unit tested) returns `{ main, satellite }`: candidates are the active, pinned
  widgets, ordered urgent first then by priority (music 10, timer 5); the first owns the pill and the next one
  that can draw a satellite (`CompactSpec.satellite`, `Widget.renderSatellite`) sits beside it. The timer alone
  gets its own full pill (156x38); nothing active or pinned gives the clock.
- **Alerts take the pill.** When a period ends the timer reports itself `urgent` for six seconds: it takes the
  main pill even from the music (and even if unpinned), glows in the colour of what comes next and says "Break
  time" or "Back to focus"; then the layout returns. Reduced motion keeps the glow steady.
- The pill and the satellite are centred as one group in a flex `.stage`, so the pair shifts together when the
  timer appears. `island.setSize` reports the union width (pill, 8 px gap, satellite), so the host's hit rect for
  the middle click covers both. The window is still sized once (ADR-5); expanded was 400x260 to fit the timer, then 430x150 once it became one page at a time (ADR-13).
- Pins are saved by reading the settings, changing only `compactWidgets` and writing them back
  (`ui/src/compactPins.ts`), because `settings.update` replaces the whole record.

### ADR-13: Settings are a page of the island; the expanded island is a pager

The expanded island shows **one page at a time** instead of stacking every widget: one page per enabled widget, in the
user's order, then a built-in **Settings** page. It is a scroll container with snap points (`.pager`), 430x150 (so the
window is smaller than the 400x260 stack it replaced). The wheel moves one page per gesture (movement builds up to a
threshold, then a short lock swallows momentum; `pager.ts` holds the pure rules), a column of dots in the right
margin shows and sets the page, and the last dot is a gear (Settings). The island opens on the page of whatever owns
the compact pill (music playing opens the player, a running timer opens the timer), else the first page.

Settings live inside the island, not in a second window, so there is one window and one WebView. The cost is that
the island never takes keyboard focus (ADR-5, ADR-7): Settings is clicks only (switches and arrows). Anything that
needs typing, such as a hotkey recorder, has to make the island activatable while it records; that is future work.
The tray's "Settings..." shows the island if hidden and posts `host.openSettings`, and the island expands onto the
Settings page.

- **Version 1 has one section, Widgets:** turn widgets on and off and put them in order (`ui/src/settings/`). Each
  new topic becomes another page. Changes save at once through `patchSettings` and apply **live**: `Island.setWidgets`
  re-reads the compact owners, rebuilds the pages and stays on the current one. The timer and media state live in the
  host, so nothing is lost.
- **The order is the order of the pages.** It used to be fixed per widget (`expandedOrder`) while the list order only
  decided the compact fallback, so reordering did nothing. Now the list is the page order, and the compact pill's idle
  widget is the one marked `Widget.fallback` (the clock), wherever it sits.
- **The clock is locked** (`WidgetDescriptor.Locked`): it is the idle pill and cannot be turned off.
  `AppSettings.Normalized` puts a locked widget back if a hand edit removed it. The default order is player, timer,
  clock (`WidgetCatalog.All`).
- **Settings version 3.** `MigratedFrom` puts an older file's list in the order the island used to stack widgets
  (player, timer, clock), so an upgraded install looks the same. `JsonSettingsStore` migrates from the file's own
  version, not only unversioned files. From version 3 on the order is the user's and is left alone.
- In the browser mock the settings live in `localStorage`, so a reload keeps your choices.

### ADR-14: Updating from GitHub Releases, opt-in

Peninsula can update itself from this repository's GitHub Releases, without a second installer technology: the release
workflow already produces the Inno Setup installer, so the app downloads that and runs it silently. (Velopack would give
delta updates, but it replaces Inno and the whole release flow; for a ~55 MB per-user app that was not worth it.)

- **Opt-in.** The only network use in the app. `AppSettings.CheckForUpdates` is off by default; nothing contacts GitHub
  until the user turns it on in the island's Updates page (or presses "Check now", which is an explicit request).
  Then `UpdateService` looks at most once a day (`LastUpdateCheck`, so a restart does not repeat it), starting 30 s
  after launch. The request is one unauthenticated `GET api.github.com/repos/<owner>/<repo>/releases/latest` with the
  user agent `Peninsula-Updater`; no identifier or setting is sent.
- **Core decides, the host does.** `UpdateService`, `AppVersion` (semantic-version ordering) and
  `GitHubReleaseParser` are in Core with no OS types; `IUpdatePlatform` is the seam (HTTP, download, signature check,
  start installer). `WindowsUpdatePlatform` implements it and only talks HTTPS to `github.com` and `api.github.com`.
  Developer builds (version `0.0.0`, the default in `Directory.Build.props`) never check.
- **What is accepted.** A non-draft, non-prerelease release whose tag is newer than the running version, with an asset
  named `Peninsula-Setup-<ver>-win-x64.exe` and a `SHA256SUMS` asset, both under this repository's
  `/releases/download/` path. The installer's SHA-256 must match `SHA256SUMS`. If the running `Peninsula.exe` has a valid
  Authenticode signature (once code signing is on), the installer must also have one
  (`WinVerifyTrust`), so the updater hardens itself when signing arrives. Until then only the checksum protects
  against a damaged download, not against a compromised release.
- **Installing.** The user presses "Install and restart". A hidden PowerShell waits for the app to exit (releasing the
  `AppMutex`), runs Setup with `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS`, and a `[Run]` entry that
  only applies to silent installs starts the new version. Settings in `%APPDATA%\Peninsula` are never touched.
- **Failures are quiet.** Offline, rate limits, a bad checksum or signature all leave the app running on its current
  version with a message on the Updates page, and the next daily check tries again.
- **Bootstrap.** Versions before the first updater release cannot update themselves; install that one by hand.

### ADR-15: Clipboard history, memory only and off until enabled

The Clipboard widget remembers copied text and pastes an item back with one click. Because it sees everything the user
copies, it is built to remember as little as possible.

- **Opt-in by being a widget.** It is in the catalog with `DefaultEnabled: false`, so a fresh install or an update never
  starts recording on its own (`MigratedFrom` only adds default-enabled widgets, so the settings version did not change).
  `ClipboardService.SetCapturing` follows whether `"clipboard"` is in `EnabledWidgets`: the host applies it at startup
  (`PeninsulaApp.ApplyClipboardSetting`) and `settings.update` applies it on every change. Turning the widget off stops
  the listener and **forgets everything**, pins included.
- **Memory only.** `ClipboardHistory` lives in Core and is never written to disk; quitting Peninsula forgets it. It keeps
  the newest 25 items plus up to 10 pinned ones, ignores whitespace-only text and anything over 20,000 characters, and
  moves a repeated copy to the top instead of duplicating it. The UI only receives a 200-character preview and acts by item
  id, so a large item is never shipped over the bridge.
- **Platform seam.** `IClipboardSource` is raw OS access (watch, write, send paste); history rules are platform-neutral and
  tested with a fake source. `WindowsClipboardSource` runs one thread with a message-only window and
  `AddClipboardFormatListener`, so nothing is read while capturing is off.
- **Secrets are skipped.** A clipboard that carries `ExcludeClipboardContentFromMonitorProcessing`, or
  `CanIncludeInClipboardHistory` or `CanUploadToCloudClipboard` set to 0, is not recorded: password managers set these.
  Peninsula's own writes carry a private marker format (`Peninsula.Internal`) so they do not echo back into the history.
- **Paste.** A click writes the text to the clipboard and sends Ctrl+V with `SendInput` after about 60 ms. The island window
  is `WS_EX_NOACTIVATE`, so the app you were using keeps the focus. Windows blocks input into elevated windows (UIPI) from a
  normal process, so pasting into an app run as administrator does nothing; the text is still on the clipboard.
- **Wheel.** The pager used to turn a page on every wheel event. A list inside a page marks itself `data-wheel-scroll`; the
  island lets it scroll while it can (`canScrollFurther`) and turns the page at its first or last row.
- Not in version 1: images and files, search (the island never has keyboard focus), keeping history across restarts.

### ADR-16: Keyboard shortcuts that cannot take your keys away

A global hotkey (`RegisterHotKey`) removes its combination from **every** app, so registering `Ctrl+C` or `Alt+F4` would
break them everywhere. The shortcuts are therefore limited by rules, not just validated for syntax.

- **Actions** (`ShortcutCatalog`, stable ids kept in settings): `toggleVisibility` (default `Win+Alt+P`), `toggleExpanded`
  (default `Win+Alt+O`), `nextPage`, `previousPage`, `pomodoroToggle`, and `open:<widgetId>` for each widget. Only the first
  two have defaults; the rest start unbound so Peninsula takes no key without a choice.
- **Settings.** `AppSettings.Shortcuts` maps an action id to a combination (empty text: no shortcut); only differences from
  the defaults are saved. The old `toggleHotkey` is read once and moved into `Shortcuts["toggleVisibility"]`
  (`Normalized()`), then disappears from the file. A combination that does not parse is dropped, so the action has its
  default again.
- **The rules** (`HotkeyPolicy`, unit tested as a matrix, reasons shown on the Shortcuts page):
  1. The combination must contain the **Windows key**, or all of **Ctrl+Alt+Shift**. Plain `Ctrl+x`, `Alt+x` and
     `Ctrl+Shift+x` belong to apps.
  2. `Win` plus a single key is always refused: Windows owns that namespace.
  3. `Win+Ctrl+x` and `Win+Shift+x` refuse the ones Windows uses (virtual desktops, narrator, snip, restore windows ...), plus
     digits and Space (input language and taskbar apps); `Win+Alt+x` refuses Game Bar (`G R B`), the clock flyout (`D`),
     `M K T` and digits (jump lists); `Win+Ctrl+Alt+Shift` refuses the Office key combinations.
  4. `Ctrl+Alt+Shift` without Win only with a digit or F-key: `Ctrl+Alt` is AltGr on many layouts, and AltGr+Shift+letter
     types characters.
  5. Two actions never share a combination. A combination another app already owns fails `RegisterHotKey` and shows as
     "In use by another app"; the previous shortcut keeps working. The tables go stale as Windows adds shortcuts, so that
     last check is the safety net, and the tables are the one place to extend.
- **Registering.** `IHotkeyService` takes an id per shortcut. `WindowsHotkeyService` keeps one message-loop thread that owns
  every registration (hotkeys belong to the registering thread); register and unregister calls from other threads are queued
  to it. A change registers the new combination under a fresh native id before releasing the old one, so a failed change
  never leaves an action without its working shortcut. `Pressed` is raised from the thread pool, never from that thread,
  because `ShortcutManager` holds a lock while it waits for the thread. `ShortcutManager` (Core) applies the table, reports a
  status per action and raises `ActionTriggered`.
- **Doing the actions.** The timer shortcut runs in Core (`Pomodoro.Start` / `Pause`). The rest need the window:
  `MainWindow.RunShortcut` shows the island if it is hidden, then posts `host.toggleRequested`, `host.pageRequested` or
  `host.openPage`.
- **Recording** (`IShortcutRecorder`, `WindowsShortcutRecorder`). The island never takes keyboard focus, so a Record button
  cannot read keys itself. Pressing it makes the host install a low-level keyboard hook (`WH_KEYBOARD_LL`) on a short-lived
  thread: Esc, `shortcuts.cancelRecord`, the first complete combination, or 8 seconds end it. It swallows the keys it sees so
  they neither type into an app nor fire a registered hotkey, and keeps only the final combination. The key logic is
  `ShortcutKeyTracker` (Core, tested); after the combination is complete the hook waits (at most 1.5 s) for the held keys to
  come up so no app sees a key-up for a key whose key-down was swallowed. Combinations Windows takes before any hook
  (`Win+L`, `Ctrl+Alt+Del`) cannot be recorded, and the policy refuses them anyway.
- **Startup repair.** A saved shortcut the rules now refuse (for example an old `toggleHotkey` of `Ctrl+Shift+Space`) goes back
  to its default for actions that have one, is saved that way, and a tray balloon says so, so the island can always be shown.
- **UI.** A Shortcuts page after Settings (keyboard dot): one row per action with key caps, Record, Clear and Reset. The
  list scrolls with the wheel (`data-wheel-scroll`: a list that can still move takes the wheel, the pager only at its ends).
  The browser mock has a fake recorder and a TypeScript copy of the rules; a test runs the same cases as the C# matrix.
- **Not changed:** keys are still letters, digits, F1-F24 and Space (no arrows or punctuation).

### ADR-17: The island is locked to a screen slot and moved by dragging

The island sits in one of six slots: the top or bottom edge of a screen, at the left, middle or right
(`IslandPlacement`: edge, position, screen). No pixels are saved, so a change of resolution or scaling cannot strand it.
The values `left` and `right` as edges are reserved for an upright pill on the sides.

- **Moving it** is a middle-button drag on the island (ADR-7): it follows the pointer and locks to the nearest slot on
  release (`PlacementCalculator.Nearest`: the screen under the pointer, the top or bottom half, and lines a quarter of the
  way in from each side). There is no picker and no "move mode", so the island never stops being click-through.
  The Settings page says how, because a gesture cannot be seen.
- **Showing where it will go.** While dragging, `SlotOverlay` draws the six slots of the screen under the pointer and lights the
  one a release would pick (the same `Nearest` call, so it cannot disagree). They are small click-through WPF windows, not
  one screen-sized one, which would cost more and could read as a fullscreen app. On release the island glides into the slot;
  the window is first shifted so that the pill stays put while the page changes which side it draws it on
  (`PlacementCalculator.OriginKeeping`). With Windows animations off, both happen at once.
- **Geometry** is pure Core code in physical pixels. A slot is inside the screen's work area (above the taskbar), with an
  8 DIP margin scaled per screen. The window goes flush into the slot and the page draws the pill against the same side of
  the window (`placement.changed`), so a corner pill sits in the corner and grows inward.
- **Screens.** `IMonitorProvider` identifies a screen by its device interface name, which survives re-docking. While the
  chosen screen is unplugged the island uses the primary one and remembers the choice; choosing the primary is saved as
  "whichever is primary".
- **Mixed DPI.** The host places the window with `SetWindowPos`, not WPF's `Left`/`Top`. Coming from another screen it moves
  to that screen first, so WPF settles the window's size before the slot is worked out. It places again after a DPI, screen
  or work-area change, but never during a drag.
- **Fullscreen** tucks the island only when the fullscreen app is on the island's screen.

### ADR-18: The island's look and size are presets

The user picks a look on the Appearance page (`IslandAppearance`, setting `appearance`): **capsule** (the original), **notch**,
joined to the top or bottom edge, or **rounded**, and a size: small (85%), normal or large (120%). Presets rather than free
width, height or drag handles, because the island takes clicks only and every widget is laid out for fixed sizes.

- **The page draws it.** `data-look` on the stage, next to `data-edge`, changes corner radii and, for the notch, removes the
  border on the joined side. The page applies its own change and saves it; there is no extra bridge channel.
- **The host follows.** `settings.update` reaches `AppearanceService`; the window of a notch goes flush against the top or
  bottom of the work area (`PlacementCalculator.WindowOrigin`, `flush`), keeping the side gap in corners, and the drag
  outlines take the same shape.
- **Size is a zoom of the whole page** (WebView2 `ZoomFactor`), so no widget knows about it and text stays sharp. Sizes on the
  bridge (`island.setSize`) stay in page pixels; the host multiplies them by the scale for its window, the middle-click
  hit test and the outlines. The window is rounded up to whole DIPs so the zoomed page is never smaller than the island.
  A plain browser does not show the size.
- **The closed pill has layouts** (`pill`: `full` default, `mini`, `circle`, `disc`, `wave`; anything else reads as
  `full`). The page does it all (`compactSize.ts`, `data-pill`, `CompactSpec.shapeSizes`) and the host just hears a
  smaller `island.setSize`. It widens to the full pill while there is something to read: for 3 s after a new track
  (`widgets/peek.ts`, `wide`) and while a timer alert shows (`urgent`). Every layout is as tall as Full and keeps
  its disc size (Circle's is smaller, to leave the beat room), so only the width changes. The layouts differ for the
  player only: the clock and timer look the same in all the small ones, and the satellite never changes. Compact views
  get the current shape through `WidgetContext.shape`. The player draws plain bars for Wave (`barShapes`), and for
  Circle the chosen visualizer style around the disc (framed bars have no empty middle, so it uses the sunburst). Disc
  draws no beat and so never starts the audio capture.
- **Not built:** curved "shoulders" like a MacBook notch, which would need the window to be wider than the pill.

### ADR-19: The controls are taught by using them

- **Why:** the island is click-through and opens with a middle click (ADR-7), which nobody guesses.
- **Decision:** a welcome tour that waits for each control to be used (open, scroll, click away, drag, hide and show),
  then offers start with Windows and update checks. It shows until it is finished or skipped (setting `tourSeen`;
  a file without it counts as not seen, so an existing install sees it once), and again from the tray's "Show tour"
  or the Help page.
- **How:** the steps are a pure state machine (`ui/src/tour/tour.ts`). While it runs it takes the closed pill (two
  lines, 250x38, no satellite) and the panel (one card instead of the pages). The closed pill is click-through, so
  `Next` and `Skip tour` are on the card. Dragging and hiding happen in the host, hence `host.islandDropped` and
  `host.visibilityChanged`.
- **Help** is the last page: the same controls as a list, with the shortcuts that are actually registered.
- **Not covered:** a touchpad without a middle click can open the island with the shortcut but cannot drag it.

### ADR-6: Local-only data

Settings live in `%APPDATA%\Peninsula\settings.json`. There is no account and no telemetry. Anything
that would send data off the machine (for example a weather widget) must be opt-in and documented.

## Known risks

- **Transparent window.** WebView2 normally cannot render over a transparent WPF window
  (`AllowsTransparency`). The host uses `WebView2CompositionControl`, which is the supported way to do
  it, but it has not been verified on a real machine yet. Fallback options: a layered window with
  per-pixel alpha, or an opaque black window with rounded region clipping.
- **Global mouse hook.** The middle-click gesture needs a system-wide low-level hook. Some security
  tools flag those. The hook only inspects button presses (and mouse moves while the island is being dragged), never records anything, and the callback is
  tiny because Windows unhooks a callback that stays slow. Middle-clicking the island's area is claimed
  by the island (for example it cannot close a browser tab that sits under it).
- **Keyboard hook while recording a shortcut.** Recording needs a system-wide low-level keyboard hook, which security tools
  notice more than a mouse hook. It exists only for the few seconds after an explicit click on Record, and the code keeps
  nothing but the final combination (`WindowsShortcutRecorder`, ADR-16).
- **Glass look.** The island is a translucent tint, not a real blur of what is behind it: Windows
  blur-behind does not work on a layered (`AllowsTransparency`) window. A true frosted effect would
  need a different window type and is a separate spike.
- **Per-monitor DPI and multi-monitor.** Placement uses physical pixels (ADR-17); moving between screens with different
  scaling is where the WebView is most likely to misdraw, so check it after upgrading WebView2 or .NET.
- **Notification access.** Reading other apps' notifications uses `UserNotificationListener`, which
  requires the user's permission and package identity (MSIX packaging may be needed). Spike this early.
