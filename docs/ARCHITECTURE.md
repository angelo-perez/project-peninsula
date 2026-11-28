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
| `island.watchPointer` | request | Ask the host to watch the cursor while the island is hovered (WebView2 does not reliably fire `mouseleave` when the pointer exits the window) |
| `host.fullscreenChanged` | event | A fullscreen app started or stopped |
| `host.pointerLeft` | event | The cursor left the island window after `island.watchPointer` |

When the UI runs outside WebView2 it uses a mock bridge, so UI work does not need the host.

### ADR-5: Window sizing

The native window is sized to the island, so transparent pixels never block clicks on apps behind it.
To keep animation smooth the UI follows one rule: when growing, resize the window first and then
animate the pill; when shrinking, animate the pill first and then resize the window.

### ADR-6: Local-only data

Settings live in `%APPDATA%\Peninsula\settings.json`. There is no account and no telemetry. Anything
that would send data off the machine (for example a weather widget) must be opt-in and documented.

## Known risks

- **Transparent window.** WebView2 normally cannot render over a transparent WPF window
  (`AllowsTransparency`). The host uses `WebView2CompositionControl`, which is the supported way to do
  it, but it has not been verified on a real machine yet. Fallback options: a layered window with
  per-pixel alpha, or an opaque black window with rounded region clipping.
- **Per-monitor DPI and multi-monitor.** The window is currently placed on the primary monitor using
  device-independent units. Positioning on other monitors and mixed-DPI setups is on the roadmap.
- **Notification access.** Reading other apps' notifications uses `UserNotificationListener`, which
  requires the user's permission and package identity (MSIX packaging may be needed). Spike this early.
