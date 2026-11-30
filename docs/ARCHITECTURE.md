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
| `host.fullscreenChanged` | event | A fullscreen app started or stopped |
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
uses it to compute the pill rectangle for middle-click hit testing (centred at the window's top edge).
The animation is pure CSS inside a fixed window.

### ADR-7: Input model (middle click, never hover)

An island that reacts to hover or catches clicks gets in the way: it covers browser tabs and
toolbars until you close it. So the island is click-through and only a deliberate gesture opens it.

- **Middle click on the island** expands or collapses it. A global low-level mouse hook
  (`WindowsMouseHook`, `WH_MOUSE_LL`) sees the click even though the window is click-through, swallows
  it (the app behind never receives it) and raises `host.toggleRequested`. All other clicks, single or
  double, left or right, pass through untouched.
- **While expanded**, the window accepts real clicks. A click anywhere else raises
  `host.dismissRequested` and still reaches its target.
- **Rejected:** hover (blocks content, and WebView2 loses `mouseenter`/`mouseleave` on a non-activating
  window), double left click (the first click would leak to the app behind), double right click (the
  first click would open that app's context menu).
- The click decisions live in Core (`IslandPointerFilter`, unit tested); the hook only supplies
  coordinates and swallows when told to.
- **Hide/show shortcut:** `WindowsHotkeyService` registers `settings.toggleHotkey` (default `Win+Alt+P`)
  with `RegisterHotKey` on its own message-loop thread. If another app owns it, a tray balloon says so
  and the tray menu item "Hide / Show island" still works.

### ADR-8: Now Playing via the system media transport controls

The widget does not talk to Spotify, browsers or players one by one. Windows already aggregates them as media
sessions (`GlobalSystemMediaTransportControlsSessionManager`), and `WindowsMediaSessionService` follows the
session Windows calls current. Core owns the shape (`MediaState`, `MediaBridge`) and Windows only fills it in.

- SMTC raises several events per change on thread-pool threads, so they are coalesced into one refresh (80 ms).
- Position is a snapshot at `LastUpdatedTime`; the service advances it to now, and the UI keeps counting with a
  timer that only runs while playing. No polling in the host.
- Cover art is read once per track and sent as a `data:` URL (capped at 1.5 MB). It stays on the machine.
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

### ADR-10: Audio-reactive equalizer bars

The five thin bars in the player pill follow the real audio, not a timer.

```
 WASAPI loopback (default output) -> mono ring buffer -> every ~33 ms: 2048-sample Hann FFT
   -> 5 log bands (60 Hz-14 kHz, +3 dB per band tilt) -> dB to 0..1 -> per-band auto gain
   -> attack/release smoothing (25 ms up, 160 ms down) -> `media.spectrum { bands }` -> bars (scaleY, 40 ms transition)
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
  top, so `BandAutoGain` scales each band against its own recent peak (it rises at once, falls with a 6 s time
  constant). A minimum reference (0.3) caps the lift at about 3.3x so silence and hiss are not blown up into
  movement. The reference and smoothing numbers are single constants, easy to retune by ear.
- **Silence and devices.** WASAPI sends no packets in silence, so a timer, not the packets, drives the output and
  the bars fall to zero. A change of the default output device restarts capture; repeated failures raise
  `Failed`, the controller reports `available: false`, and the UI falls back to a plain CSS animation so
  "playing" is still visible. Once everything has settled at zero only an occasional frame is sent.
- **Privacy.** Loopback needs no microphone permission; samples are analysed in memory and dropped, never
  stored or sent. It hears the whole output (not only the tracked player). The `audioVisualizer` setting
  (default on) turns it off, and the README privacy section says so.
- **Possible later:** per-app capture with Windows process loopback, to follow only the tracked player.

### ADR-6: Local-only data

Settings live in `%APPDATA%\Peninsula\settings.json`. There is no account and no telemetry. Anything
that would send data off the machine (for example a weather widget) must be opt-in and documented.

## Known risks

- **Transparent window.** WebView2 normally cannot render over a transparent WPF window
  (`AllowsTransparency`). The host uses `WebView2CompositionControl`, which is the supported way to do
  it, but it has not been verified on a real machine yet. Fallback options: a layered window with
  per-pixel alpha, or an opaque black window with rounded region clipping.
- **Global mouse hook.** The middle-click gesture needs a system-wide low-level hook. Some security
  tools flag those. The hook only inspects button presses, never records anything, and the callback is
  tiny because Windows unhooks a callback that stays slow. Middle-clicking the island's area is claimed
  by the island (for example it cannot close a browser tab that sits under it).
- **Glass look.** The island is a translucent tint, not a real blur of what is behind it: Windows
  blur-behind does not work on a layered (`AllowsTransparency`) window. A true frosted effect would
  need a different window type and is a separate spike.
- **Per-monitor DPI and multi-monitor.** The window is currently placed on the primary monitor using
  device-independent units. Positioning on other monitors and mixed-DPI setups is on the roadmap.
- **Notification access.** Reading other apps' notifications uses `UserNotificationListener`, which
  requires the user's permission and package identity (MSIX packaging may be needed). Spike this early.
