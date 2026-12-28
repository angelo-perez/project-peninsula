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

- Everything builds on Windows: `dotnet build` has 0 errors and one warning (CA1001 in `App`), 438 .NET tests and 328 UI tests pass.
- The island runs: transparent glass pill with the Clock widget. It is click-through; **middle click** on it expands or collapses it, **middle drag** moves it, a click elsewhere dismisses it, `Win+Alt+P` (setting `toggleHotkey`) or the tray item hides and shows it. See ARCHITECTURE.md ADR-7.
- Widgets: Clock and Now Playing (SMTC, ADR-8). While media plays, the compact pill becomes a spinning-disc player and the clock pill returns when idle (ADR-9). Design work without the host: `npm run dev`, then `__peninsulaMock.emit(...)` in the browser console. Settings persist to `%APPDATA%\Peninsula\settings.json`.
- The player pill's visualizer listens to system audio (WASAPI loopback via NAudio, ADR-10, setting `audioVisualizer`); it only runs while the pill is visible and playing. It is drawn on a canvas in one of six looks (setting `visualizerStyle`, default `framed`; `visualizer.ts`); `visualizerSensitivity` (0.5 to 2, default 1) tunes how hard it reacts (also a slider in the picker), chosen from a strip of previews opened by the waveform button in the expanded player. Settings written from the UI go through `patchSettings` (`settingsWriter.ts`).
- Pomodoro widget (ADR-11, ADR-12): the timer lives in Core (`PomodoroTimer`), the host plays a synthesised chime (`WindowsAlertSound`), the UI mirrors it (`pomodoroStore.ts`). Settings `pomodoro` and `compactWidgets`; with music and timer both showing, the timer is a small satellite pill beside the player pill, and the pins in the expanded panel choose what may take the compact pill. Browser mock: `__peninsulaMock.request('pomodoro.configure', { workMinutes: 0.1, breakMinutes: 0.1 })` makes a cycle last seconds.
- Settings files carry `settingsVersion`; an older file gets later widgets appended once (`AppSettings.MigratedFrom`, `WidgetDescriptor.Since`; version 3 also put the list in the old stacking order). Bump `CurrentVersion` and give a new widget the right `Since` when adding one.
- Expanded island = pager (ADR-13): one page per enabled widget (user order) then a Settings page, scrolled a page at a time (wheel or dots), 430x150, opening on the page of the compact owner (`ui/src/pager.ts`, `Island.mountExpanded`). Settings live in the island (tray "Settings..." posts `host.openSettings`): version 1 only has Widgets (on/off and order, the clock is locked and is the compact fallback), applied live through `Island.setWidgets`. The island never has keyboard focus, so settings are clicks only; a shortcut recorder therefore listens through a short-lived keyboard hook (ADR-16). Add new settings as more pages (`ui/src/settings/`). Browser mock keeps settings in localStorage.
- Placement (ADR-17): six slots (top/bottom × left/middle/right) on any screen, setting `placement` (edge, align, monitor; no pixels). Core does the geometry (`Placement/`), `WindowsMonitorProvider` lists screens, the host places with `SetWindowPos` in physical pixels and draws drop outlines while dragging (`SlotOverlay`, WPF); the UI only aligns the pill (`ui/src/placement/`). `left`/`right` edges are reserved for upright pills (not built).
- Appearance (ADR-18): setting `appearance` = `{ look: capsule|notch|rounded, size: small|normal|large, pill: full|mini|circle|disc|wave }`, picked on the Appearance page (after Settings). The page draws the look (`data-look`, `ui/src/appearance/`); the host applies the size as WebView2 `ZoomFactor` and keeps pill and window sizes in page pixels, and puts a notch flush against the top or bottom edge. The pill layout is UI only (`compactSize.ts`, `data-pill`, `shapeSizes`, `WidgetContext.shape`) and widens on a new track (`widgets/peek.ts`) or a timer alert; the player draws it in `nowplaying.ts` / `visualizer.ts`. Looks, sizes and the layouts are confirmed by hand.
- Welcome tour (ADR-19): `ui/src/tour/` (`tour.ts` steps, `tourView.ts` pill and card), setting `tourSeen`; the island runs it until it is done or skipped, the tray's "Show tour" and the Help page (`settings/helpPage.ts`, last page) replay it. The host posts `host.islandDropped` and `host.visibilityChanged` for it. Browser mock: clear `tourSeen` in localStorage `peninsula.mockSettings`, then emit the host events. Drag, hide/show and click-away need a check by hand.
- Updates (ADR-14): opt-in (`checkForUpdates`, default off). `UpdateService` (Core) reads GitHub Releases through `IUpdatePlatform` (`WindowsUpdatePlatform`: HTTPS to GitHub only, `WinVerifyTrust`, hidden PowerShell waits for exit then runs Setup silently); verifies `SHA256SUMS` (+ signature once the app is signed). Dev builds (`0.0.0-dev`, set in `Directory.Build.props`) never check; releases pass `-p:Version=`. UI: Updates page after Settings (`settings/updatesPage.ts`, `updates/`), tray "Check for updates..." posts `host.openUpdates`. Browser mock fakes a 0.3.0 release. Needs a hands-on test between two real releases.
- Clipboard widget (ADR-15): off by default (`DefaultEnabled: false`); while enabled, `ClipboardService` (Core) records copied text in memory only (25 items + 10 pins, `ClipboardHistory`), `WindowsClipboardSource` watches with `AddClipboardFormatListener`, skips password-manager content and its own writes, and a click pastes via `SendInput` Ctrl+V. Turning the widget off forgets everything. UI: `widgets/clipboard.ts` + `clipboardStore.ts`; a list marked `data-wheel-scroll` gets the wheel before the pager. Browser mock: `__peninsulaMock.request('clipboard.simulateCopy', 'text')`.
- Keyboard shortcuts (ADR-16): several global shortcuts, not one. `ShortcutCatalog` lists the actions (`toggleVisibility` `Win+Alt+P` and `toggleExpanded` `Win+Alt+O` have defaults; `nextPage`, `previousPage`, `pomodoroToggle`, `open:<widgetId>` start unbound); `AppSettings.Shortcuts` keeps only what the user changed (old `toggleHotkey` is migrated by `Normalized()`). `HotkeyPolicy` refuses combinations Windows or apps use (must have Win, or Ctrl+Alt+Shift with a digit/F-key; no `Win`+key alone; reserved `Win+Alt/Ctrl/Shift+x` tables); `ShortcutManager` registers them through the multi-hotkey `IHotkeyService` (`WindowsHotkeyService`: one thread owns all registrations, `Pressed` is raised from the thread pool to avoid a lock deadlock). The timer shortcut runs in Core, the rest in `MainWindow.RunShortcut` (events `host.toggleRequested`, `host.pageRequested`, `host.openPage`). Recording: `IShortcutRecorder` / `WindowsShortcutRecorder` (`WH_KEYBOARD_LL` only while recording; key logic in `ShortcutKeyTracker`). UI: Shortcuts page after Settings (`ui/src/shortcuts/`), lists use `data-wheel-scroll` so the wheel scrolls them before turning the page; the mock has a fake recorder and a TS copy of the rules (`mockHost.ts`, tested against the same cases as `HotkeyPolicyTests`). Keep both rule tables in step. Settings version is still 3 (the migration needs no bump).
- Written but not yet confirmed by hand on Windows: the Clipboard widget (capture, paste into the previous app, secret skipping), Now Playing (including the compact player pill, audio-reactive ring, and CPU cost while playing), the Pomodoro chime and the split island, autostart, fullscreen tucking, the mouse hook, and the keyboard shortcuts (the hotkeys, the Record hook, the page and widget jumps).
- Cover art is re-read on property changes and after a track change (ADR-8, `ArtworkTracker`). To debug a player's covers set `PENINSULA_DEBUG_MEDIA=1` and read `%TEMP%\peninsula-media.log`.
- App icon: `src/Peninsula.App/Assets/peninsula.ico` (exe, tray via a WPF resource, installer `SetupIconFile`), generated by `tools/make-icon.ps1`; rerun the script only to change the design.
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

Confirm the paged island, its Settings and Shortcuts pages by hand (the wheel must reach the page while expanded; try Record and the shortcuts on a real desktop), then extend it (start with Windows / fullscreen / visualizer toggles, Pomodoro options) or pick the next widget from ROADMAP.md (the Inbox or the volume mixer; clipboard history is built, check it by hand first).
