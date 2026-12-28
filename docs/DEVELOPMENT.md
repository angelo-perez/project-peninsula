# Developing Peninsula

[![CI](https://github.com/angelo-perez/project-peninsula/actions/workflows/ci.yml/badge.svg)](https://github.com/angelo-perez/project-peninsula/actions/workflows/ci.yml)

## Build and run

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

Only one copy runs at a time, so quit an installed Peninsula first. Leave **Start with Windows** off while running
from source.

**Hot reload while working on the UI** (two terminals):

```powershell
# terminal 1: the UI dev server
cd ui
npm run dev

# terminal 2: the native host, pointed at the dev server
$env:PENINSULA_UI_URL = "http://localhost:5173/"
dotnet run --project src/Peninsula.App
```

**Work on the UI without the host.** `npm run dev` also works in any browser: the UI falls back to a mock bridge with
a fake track. In the console, `__peninsulaMock.emit('media.changed', { ... })` simulates playback changes (see
[`bridge.ts`](../ui/src/bridge.ts)).

**VS Code.** Open the folder and press F5 with the "Peninsula" configuration; `.vscode` has the tasks.

**Tests and checks:**

```powershell
dotnet build
dotnet test
cd ui; npm run typecheck; npm test
```

If `npm` fails in PowerShell with an execution-policy error, use `npm.cmd`, or run from `cmd`.

## Installer and releases

To build the installer (needs [Inno Setup 6](https://jrsoftware.org/isinfo.php)):

```powershell
cd ui; npm install; npm run build; cd ..
dotnet publish src/Peninsula.App -c Release -r win-x64 --self-contained true -o publish/win-x64
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" /DAppVersion=0.1.0 installer\Peninsula.iss
```

The installer is written to `publish\Peninsula-Setup-0.1.0-win-x64.exe`. (If Inno Setup is installed for all users,
`ISCC.exe` is under `C:\Program Files (x86)\Inno Setup 6` instead.)

Pushing a tag like `v0.6.0` makes GitHub Actions (`.github/workflows/release.yml`) build the installer and a portable
zip and attach them to a new release. See [SIGNING.md](SIGNING.md) for code signing.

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
docs/                          Architecture decisions, roadmap and this page
```

[ARCHITECTURE.md](ARCHITECTURE.md) has the decisions (why .NET and WebView2, the bridge channels, window sizing, the
input model, the keyboard shortcut rules) and the known risks.

## Settings file

Most settings are chosen in the island. All of them are stored in `%APPDATA%\Peninsula\settings.json`:

```jsonc
{
  "enabledWidgets": ["nowplaying", "pomodoro", "clock"],  // also on the Settings page; the order is the order of the pages
  "compactWidgets": ["nowplaying", "pomodoro"],  // which widgets may take the closed pill (the pins in the panel)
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
  "appearance": {               // the Appearance page
    "look": "capsule",          // capsule, notch or rounded
    "size": "normal",           // small, normal or large
    "pill": "full"              // full, mini, circle, disc or wave
  },
  "audioVisualizer": true,      // false: the visualizer uses a plain animation and never listens
  "visualizerSensitivity": 1,   // 0.5 to 2: higher reacts harder to beats
  "visualizerStyle": "framed",  // framed, sunburst, segments, breathing, blob or dots
  "checkForUpdates": false,     // true: ask GitHub once a day for a newer release
  "tourSeen": true,             // false: the welcome tour runs at the next start
  "shortcuts": {                // only what you changed; modifiers (Win, Ctrl, Alt, Shift) + a letter, digit, F1-F24 or Space
    "toggleVisibility": "Win+Alt+P",  // the defaults are listed here for reference; "" means no shortcut
    "toggleExpanded": "Win+Alt+O",
    "nextPage": "Win+Alt+J"           // also: previousPage, pomodoroToggle, open:<widget id> (for example open:pomodoro)
  }
}
```

Quit Peninsula before editing the file by hand.

## Contributing

Issues and ideas are welcome. Please open an issue first for anything bigger than a small fix so we can agree on the
approach. A few ground rules:

- Keep `Peninsula.Core` free of WPF, WebView2 and Windows types; OS access goes behind an interface.
- New host-to-UI messages go through the bridge and get a row in the channel table in `ARCHITECTURE.md`.
- Everything stays local by default; anything networked is opt-in.
- Add tests for logic you add, and make sure `dotnet build`, `dotnet test` and `npm test` pass.
