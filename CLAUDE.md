# Project: Peninsula

A Dynamic Island-style overlay for Windows (notifications, media, focus timer, clipboard, volume
mixer, more), inspired by Navisle but an independent implementation. Do not copy Navisle code,
artwork or branding. Owner: Gelo (OnePHP).

## Stack

C# on .NET 10 (LTS) host: WPF window + WebView2. UI: TypeScript + Vite in `ui/`. Windows first,
with OS access behind interfaces in `Peninsula.Core.Platform` so macOS can be added later.
Read `docs/ARCHITECTURE.md` (decisions, bridge channels, risks) and `docs/ROADMAP.md` first.

## Layout

- `src/Peninsula.Core` platform-neutral logic. Never reference WPF, WebView2 or Windows types here.
- `src/Peninsula.Platform.Windows` Windows implementations of the Core platform interfaces.
- `src/Peninsula.App` WPF + WebView2 host (transparent topmost window, tray).
- `ui/` the island. Widgets live in `ui/src/widgets`; register them in `registry.ts` and in `WidgetCatalog.cs`.
- `tests/Peninsula.Core.Tests` xunit.

## Commands

- `dotnet build` / `dotnet test` (needs the .NET 10 SDK on Windows)
- `cd ui && npm run typecheck && npm test && npm run build`
- Installer: `dotnet publish src/Peninsula.App -c Release -r win-x64 --self-contained true -o publish/win-x64`, then `ISCC /DAppVersion=0.1.0 installer\Peninsula.iss` (Inno Setup 6; per-user, no admin). Output goes to `publish/` (git-ignored). Add `/DTesting=1` to skip the "app is running" check when testing an install while a copy is open. Never change the `AppId` GUID in the script.
- Dev with hot reload: `npm run dev` in `ui/`, then `PENINSULA_UI_URL=http://localhost:5173/` and `dotnet run --project src/Peninsula.App`

## Current state

- Everything builds on Windows: `dotnet build` has 0 errors and one warning (CA1001 in `App`), 124 .NET tests and 106 UI tests pass.
- The island runs: transparent glass pill with the Clock widget. It is click-through; **middle click** on it expands or collapses it, a click elsewhere dismisses it, `Win+Alt+P` (setting `toggleHotkey`) or the tray item hides and shows it. See ARCHITECTURE.md ADR-7.
- Widgets: Clock and Now Playing (SMTC, ADR-8). While media plays, the compact pill becomes a spinning-disc player and the clock pill returns when idle (ADR-9). Design work without the host: `npm run dev`, then `__peninsulaMock.emit(...)` in the browser console. Settings persist to `%APPDATA%\Peninsula\settings.json` but have no UI; an existing settings file will not list new widgets until `enabledWidgets` is edited.
- The player pill's equalizer listens to system audio (WASAPI loopback via NAudio, ADR-10, setting `audioVisualizer`); it only runs while the pill is visible and playing.
- Written but not yet confirmed by hand on Windows: Now Playing (including the compact player pill, audio-reactive bars, and CPU cost while playing), autostart, fullscreen tucking, the hotkey and mouse hook.
- Quit other overlay apps (Navisle) when testing: they sit in the same spot and catch the clicks.
- `Directory.Packages.props` has a floating `Microsoft.Web.WebView2` version; pin it.
- `TreatWarningsAsErrors` is off in the two Windows projects (one CA1001 warning left in `App`); fix it and remove that line.
- VS Code: F5 uses `.vscode/launch.json`; npm tasks call `npm.cmd` because PowerShell's default policy blocks `npm.ps1`.

## Conventions

- Host and UI talk only through the JSON bridge (`BridgeMessage.cs` mirrors `ui/src/bridge.ts`). Add new channels to the table in ARCHITECTURE.md.
- Window sizing: the host window only grows (sized once to the expanded island) and never resizes during
  animation; `island.setSize` reports the pill size. Animate in CSS only. See ADR-5.
- Everything stays local: no account, no telemetry. Anything networked must be opt-in.
- Core has analyzers with warnings as errors; keep it clean.

## Suggested next step

Confirm Now Playing by hand, then pick the next widget from ROADMAP.md (Focus timer needs no platform work).
A settings screen is also due: widget order/enable and the hotkey are only editable in `settings.json`.
