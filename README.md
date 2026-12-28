# Project: Peninsula

[![CI](https://github.com/angelo-perez/project-peninsula/actions/workflows/ci.yml/badge.svg)](https://github.com/angelo-perez/project-peninsula/actions/workflows/ci.yml)
![Platform: Windows 10/11](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![TypeScript](https://img.shields.io/badge/UI-TypeScript-3178C6)

**A Dynamic Island-style overlay for the top of your Windows screen.** A small glass pill shows the time
or the track that is playing, and expands into a richer panel when you ask it to. It stays out of your
way: clicks pass straight through it to the apps underneath, and everything stays on your machine.

> **Status: early development.** The island, its input model, a Clock, a Now Playing widget and a Pomodoro
> timer work. More widgets (notifications, volume mixer) are planned; see the
> [roadmap](docs/ROADMAP.md). Expect rough edges and breaking changes.

## What it does today

- **Compact pill.** Shows the time, with the date, in a small translucent capsule at the top centre of
  the primary screen. While something is playing it turns into a **player pill**: a spinning album disc
  with a progress ring, the title (long titles scroll), the artist and app, and a small circular visualizer
  that follows the audio. After about two minutes paused it goes back to the clock.
- **Six visualizer looks.** Framed bars (the default), sunburst, segmented ring, breathing ring, soft blob and
  dot ring. In the expanded panel, the small waveform button at the right of the player opens a strip of
  live previews; click one and the pill changes at once. The same strip has a **Sensitivity** slider. Both are
  saved (`visualizerStyle`, `visualizerSensitivity`).
- **Pomodoro timer.** Pick a focus length and a break length (25 and 5 minutes by default), start it from the
  expanded panel, and a ring counts the time down in the compact pill. When a period ends there is a soft
  chime and the pill glows and says "Break time" or "Back to focus"; the next period waits for you to press
  Start unless you turn on auto-start. With music playing too, the timer sits in a small pill beside the
  player pill, so both show without crowding. A pin beside each widget in the expanded panel chooses what
  may take the compact pill: the music, the timer, both, or neither (then it stays the clock).
- **Clipboard history (off by default).** Turn **Clipboard** on in Settings and Peninsula remembers the text you
  copy, newest first. Open its page in the expanded panel and click an item to paste it into the app you were
  using; pin items you reuse, remove one, or clear the rest. History lives in memory only and is gone when you
  quit or turn the widget off; copies a password manager marks as sensitive are skipped (see Privacy). It cannot
  paste into apps running as administrator.
- **Expanded panel.** Cover art, title, artist, previous / play-pause / next, a progress bar you can click or
  drag to seek, shuffle and repeat buttons (for players that support them), a switcher when several players
  are open, and an accent colour taken from the cover, with
  the clock below. It works with anything that reports to Windows media controls: Spotify, browsers,
  media players.
- **Three looks, three sizes.** On the Appearance page of the expanded panel, choose **Capsule** (the default), **Notch**,
  joined to the top or bottom screen edge, or **Rounded**, a softer box; and **Small**, **Normal** or **Large**.
- **Five pill layouts.** The same page sets how much the closed pill shows: **Full**, **Mini** (disc and visualizer),
  **Circle** (the beat rings the disc), **Disc** alone, or **Wave** (a long row of bars). The small layouts show just
  the time or the timer's ring and time when nothing plays, and widen for a moment to show the title of a new track, or
  that a period ended.
- **Welcome tour.** On the first start the pill walks you through the controls, moving on as you use each one. Play
  it again from the tray icon (**Show tour**) or the **Help** page, the last one in the expanded panel.
- **Never in the way.** The island is click-through. Left and right clicks always reach the app behind
  it, so it cannot cover a browser tab or a toolbar.
- **Hides over fullscreen.** It tucks into the screen edge while a fullscreen app or game runs on its screen (written,
  not yet verified on many setups).

### Using it

| Do this | To get this |
| --- | --- |
| **Middle-click** the pill | Expand or collapse it. The click is swallowed, so it never reaches the app behind. |
| **Hold the middle button** on the pill and drag | Move it. Outlines show where it can go; it locks to the lit one (top or bottom of any screen, left, middle or right) and stays there. |
| Click anywhere else while it is expanded | Collapse it. That click still goes to whatever you clicked. |
| **`Win+Alt+P`** | Hide or show the island completely. Configurable (see [Keyboard shortcuts](#keyboard-shortcuts)). |
| **`Win+Alt+O`** | Expand or collapse the island (it appears first if it was hidden). Configurable. |
| Tray icon → **Hide / Show island** or **Quit Peninsula** | Same as the shortcut, and a way out if another app already owns it. |
| Tray icon → **Show tour** | Walk through these controls again. |

Why middle-click and not hover or double-click? A hover target blocks what is behind it, and a double
click would leak its first click to the app underneath. The reasoning is in
[ADR-7](docs/ARCHITECTURE.md).

### Keyboard shortcuts

The **Shortcuts** page (the keyboard dot, after Settings) lists everything a shortcut can do: hide or show, expand or
collapse, next and previous page, start or pause the timer, and "open" for each widget's page. Only hide/show and
expand/collapse have a shortcut to begin with; the rest are yours to set. Click **Record**, then press the keys
(Esc cancels). **×** clears a shortcut, **↺** puts the default back. The page scrolls with the wheel.

A global shortcut takes its keys away from every other app, so Peninsula refuses combinations that would break
something, and the page says why:

- It must include the **Windows key** (for example `Win+Alt+K`), or all of `Ctrl+Alt+Shift` with a digit or F-key.
  Plain `Ctrl+C`, `Alt+F4` or `Ctrl+Shift+T` are never accepted.
- `Win` plus one key (`Win+D`, `Win+L` ...) and the combinations Windows and Game Bar already use
  (`Win+Alt+G`, `Win+Shift+S`, `Win+Ctrl+D` ...) are refused.
- A combination another app already owns shows "In use by another app", and the previous shortcut keeps working.

Shortcuts are saved in `settings.json` as `"shortcuts": { "nextPage": "Win+Alt+J" }` (an empty text means "no shortcut").
An older `toggleHotkey` is moved there automatically; if it is one the rules now refuse, the default comes back and a
tray notification says so.

### Settings

Open **Settings...** from the tray icon, or scroll the expanded island to its last page (the gear dot). For now it
chooses which widgets the island shows and in what order (the order is the order of the pages);
changes apply at once. The clock is always on: it is what the compact pill shows when nothing is playing. Everything
else is still edited in `%APPDATA%\Peninsula\settings.json`, which holds all the settings:

```jsonc
{
  "enabledWidgets": ["nowplaying", "pomodoro", "clock"],  // also set from Settings in the island; the order is the order of the pages
  "compactWidgets": ["nowplaying", "pomodoro"],  // which widgets may take the compact pill (the pins in the expanded panel)
  "pomodoro": {
    "workMinutes": 25,          // 1 to 180
    "breakMinutes": 5,          // 1 to 60
    "autoStartNext": false,     // true: the next period starts by itself when one ends
    "sound": true               // the chime when a period ends
  },
  "startWithWindows": false,
  "hideOnFullscreen": true,
  "placement": {                // set by dragging the island
    "edge": "top",              // top or bottom
    "align": "center",          // start (left), center or end (right)
    "monitor": null             // null follows the primary screen
  },
  "audioVisualizer": true,      // the visualizer follows the audio; false uses a plain animation (see Privacy)
  "visualizerSensitivity": 1,   // 0.5 to 2: higher reacts harder to beats, lower is calmer and fuller (also a slider in the style picker); applies the next time the pill starts listening
  "visualizerStyle": "framed",  // framed, sunburst, segments, breathing, blob or dots (also set from the expanded panel)
  "shortcuts": {                // only what you changed; modifiers (Win, Ctrl, Alt, Shift) + a letter, digit, F1-F24 or Space
    "toggleVisibility": "Win+Alt+P",  // the defaults are listed here for reference; "" means no shortcut
    "toggleExpanded": "Win+Alt+O",
    "nextPage": "Win+Alt+J",          // also: previousPage, pomodoroToggle, open:<widget id> (for example open:pomodoro)
  }
}
```

## Privacy

Everything is local: no account, no telemetry. Cover art is read from Windows and shown, never uploaded. The one
thing that can use the network is the update check, and it is **off until you turn it on** (see
[Updating](#updating)). Anything else that needs the network in the future (for example a weather widget) must be
opt-in and documented first.

**Clipboard history.** Off until you enable the Clipboard widget. While it is on, Peninsula watches the clipboard for
text and keeps the last 25 items (plus up to 10 you pin) **in memory only**: nothing is written to disk or sent
anywhere, and quitting or switching the widget off forgets it all. Text that a password manager flags as sensitive
(the standard Windows "exclude from history" markers) is never recorded, and neither is text over 20,000 characters.

**Listening to system audio.** The visualizer in the player pill follows the sound your speakers are
playing. To do that Peninsula listens to the default output device (WASAPI "loopback", the same mechanism
audio visualizers use; it needs no microphone permission and does not touch your microphone). It works out
five loudness levels about 30 times a second and throws the audio away: nothing is recorded, stored or sent
anywhere. It only runs while the player pill is on screen and something is playing, and it stops when the
island is expanded, hidden or paused. Because it hears the whole output, the bars react to everything that is
playing, not just the track shown. The style picker's previews use made-up levels and never listen. To turn it
off, set `"audioVisualizer": false` (the visualizer then uses a plain animation). The code is in [`WindowsSpectrumSource.cs`](src/Peninsula.Platform.Windows/WindowsSpectrumSource.cs).

To spot the middle click on a click-through window, Peninsula installs a low-level mouse hook. It only
looks at button presses (and at mouse moves while you drag the island), never records or stores them, and only uses
them to click or move the island. Some security tools flag any such hook; the code is in
[`WindowsMouseHook.cs`](src/Peninsula.Platform.Windows/WindowsMouseHook.cs) if you want to check.

Recording a shortcut installs a low-level keyboard hook, but only for the few seconds after you click **Record**: it ends
on the first complete combination, Esc, or after 8 seconds. It keeps just that final combination (so it does not type
into an app or fire another shortcut while you press it) and nothing else it sees is stored or logged. The code is in
[`WindowsShortcutRecorder.cs`](src/Peninsula.Platform.Windows/WindowsShortcutRecorder.cs).

## Install

Peninsula ships as a normal Windows installer, `Peninsula-Setup-<version>-win-x64.exe`. It installs for your user
only (no administrator prompt), adds a Start menu shortcut and an uninstaller in Windows' Apps list, and can
start Peninsula when you sign in. Your settings in `%APPDATA%\Peninsula` are never touched by installing or
uninstalling. It needs Windows 10 (1809+) or Windows 11 on a 64-bit PC, and carries its own .NET runtime.

Download the latest installer (and a portable zip) from the
[Releases page](https://github.com/angelo-perez/project-peninsula/releases). To build it yourself instead (needs the
.NET 10 SDK, Node.js and [Inno Setup 6](https://jrsoftware.org/isinfo.php)):

```powershell
cd ui; npm install; npm run build; cd ..
dotnet publish src/Peninsula.App -c Release -r win-x64 --self-contained true -o publish/win-x64
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" /DAppVersion=0.1.0 installer\Peninsula.iss
```

The installer is written to `publish\Peninsula-Setup-0.1.0-win-x64.exe`. (If Inno Setup is installed for all
users, `ISCC.exe` is under `C:\Program Files (x86)\Inno Setup 6` instead.)

Maintainers: pushing a tag like `v0.3.0` makes GitHub Actions (`.github/workflows/release.yml`) build both files and
attach them to a new release.

The installer is not code-signed, so Windows SmartScreen may say "unknown publisher". Choose **More info**,
then **Run anyway**.

### Updating

Peninsula can update itself, but only if you ask. In the island, scroll to the **Updates** page (the arrow dot, or
tray icon, *Check for updates...*). Turn on **Check for updates once a day**, or press **Check now**. When a newer
release exists, **Install and restart** downloads it from this repository's GitHub Releases, checks it, runs the
installer silently and starts the new version; your settings stay as they are.

What the check sends: one request to `api.github.com` asking for the latest release of this repository. No account,
no identifier, no settings. Before running a download Peninsula compares its SHA-256 with the release's `SHA256SUMS`
and, once releases are signed, also checks the digital signature. Updates
need version 0.3.0 or later: older versions have to be reinstalled by hand once. The setting is `"checkForUpdates"`
in `settings.json`; developer builds never check.

## Getting started

Requirements: **Windows 10 (1809+) or Windows 11**, the [.NET 10 SDK](https://dotnet.microsoft.com/download),
[Node.js 22+](https://nodejs.org/), and the
[WebView2 runtime](https://developer.microsoft.com/microsoft-edge/webview2/) (already part of Windows 11).

```powershell
git clone https://github.com/angelo-perez/project-peninsula.git
cd project-peninsula

# build the UI once, then run the app (it serves the built UI from the "ui" folder next to the exe)
cd ui; npm install; npm run build; cd ..
dotnet run --project src/Peninsula.App
```

**Hot reload while working on the UI** (two terminals):

```powershell
# terminal 1: the UI dev server
cd ui
npm run dev

# terminal 2: the native host, pointed at the dev server
$env:PENINSULA_UI_URL = "http://localhost:5173/"
dotnet run --project src/Peninsula.App
```

**Work on the UI without the host.** `npm run dev` also works in any browser: the UI falls back to a mock
bridge with a fake track. In the console, `__peninsulaMock.emit('media.changed', { ... })` simulates
playback changes (see [`bridge.ts`](ui/src/bridge.ts)).

**VS Code.** Open the folder and press F5 with the "Peninsula" configuration; `.vscode` has the tasks.

**Tests and checks:**

```powershell
dotnet build
dotnet test
cd ui; npm run typecheck; npm test
```

### Troubleshooting

- **Clicks seem blocked at the top of the screen.** Another overlay (for example Navisle) may be sitting in
  the same spot. Quit it while you try Peninsula.
- **`Win+Alt+P` does nothing.** Another app owns the shortcut. Peninsula shows a tray notification; pick another one
  on the Shortcuts page or use the tray menu.
- **A shortcut I recorded is refused.** The page shows the reason under the header. Try `Win+Alt+<letter>`: only the
  combinations Windows or Game Bar use are off limits.
- **`npm` fails in PowerShell with an execution-policy error.** Use `npm.cmd`, or run from `cmd`.
- **The island is missing a widget I expect.** Widgets added after your settings file was written are added
  once, automatically. If you turned one off on purpose it stays off; turn it back on in Settings.
- **The timer's chime is silent.** It plays through the default output device. Check `pomodoro.sound` is
  `true` and the volume of that device; the pill still glows when a period ends.

## How it is built

| Layer | Choice |
| --- | --- |
| Native host | C# on .NET 10 (LTS): a WPF window hosting WebView2, plus the tray icon |
| UI | TypeScript + Vite, no framework, rendered in WebView2 |
| OS integration | Windows APIs and WinRT behind interfaces in `Peninsula.Core.Platform`, so other platforms can be added |
| Tests | xunit (C#) and Vitest (TypeScript) |
| CI | GitHub Actions: UI checks on Ubuntu, host build and tests on Windows |

The rule of thumb: **the UI decides how things look, Core decides what the app does, Platform talks to the OS.**
Host and UI talk only through a small JSON message bridge.

```
src/
  Peninsula.Core/              Platform-neutral logic: bridge, settings, widget catalog, input rules, platform interfaces
  Peninsula.Platform.Windows/  Windows implementations: media sessions, mouse hook, hotkey, autostart, fullscreen
  Peninsula.App/               WPF + WebView2 host: the transparent always-on-top window and tray icon
tests/
  Peninsula.Core.Tests/        xunit tests for Core
ui/                            The island itself (TypeScript + Vite); widgets live in ui/src/widgets
docs/                          Architecture decisions and roadmap
```

Read [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the decisions (why .NET and WebView2, the bridge
channels, window sizing, the input model, how Now Playing and the compact pill work) and the known risks.

## Roadmap

Next up: a settings screen, and notifications and clipboard history. The full list, with
status, is in [docs/ROADMAP.md](docs/ROADMAP.md).

## Contributing

Issues and ideas are welcome. If you want to send a change, please open an issue first for anything bigger
than a small fix so we can agree on the approach. A few ground rules:

- Keep `Peninsula.Core` free of WPF, WebView2 and Windows types; OS access goes behind an interface.
- New host-to-UI messages go through the bridge and get a row in the channel table in `docs/ARCHITECTURE.md`.
- Everything stays local by default; anything networked is opt-in.
- Add tests for logic you add, and make sure `dotnet build`, `dotnet test` and `npm test` pass.

## About

Peninsula is inspired by the idea behind [Navisle](https://navisle.com/) and wants to go further with its
own features and polish. It is an independent implementation: no Navisle code, artwork or branding is used.

## License

Peninsula is released under the [MIT License](LICENSE).

## Code signing policy

Free code signing is provided by [SignPath.io](https://signpath.io), with a certificate from the
[SignPath Foundation](https://signpath.org). Release files are built from this repository by GitHub Actions
(`.github/workflows/release.yml`) and signed only for tagged releases that the maintainer approves.

- Maintainer, committer and approver: [Angelo Perez](https://github.com/angelo-perez).
- Privacy: Peninsula does not send data anywhere. It has no account and no telemetry; everything it stores stays in
  `%APPDATA%\Peninsula` on your PC. See [ARCHITECTURE.md](docs/ARCHITECTURE.md) (ADR-6).

Until the signing is set up, releases are unsigned and Windows SmartScreen may warn about an unknown publisher.
See [docs/SIGNING.md](docs/SIGNING.md).
