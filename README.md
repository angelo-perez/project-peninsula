# Project: Peninsula

A Dynamic Island-style overlay for the top of your Windows screen: notifications, media controls,
focus timers, clipboard history and more in one small, fast, private app.

Peninsula is inspired by the idea behind [Navisle](https://navisle.com/) and aims to go further
with extra features and polish. It is an independent implementation: no Navisle code, artwork or
branding is used, and Peninsula should keep its own name, look and assets.

> **Status: scaffold.** The island window, the native-to-UI bridge, settings and a Clock widget
> exist. The rest of the widgets are tracked in [docs/ROADMAP.md](docs/ROADMAP.md).

## Tech stack

| Layer | Choice |
| --- | --- |
| Native host | C# on .NET 10 (LTS), WPF window hosting WebView2 |
| UI | TypeScript + Vite (no framework yet), rendered in WebView2 |
| OS integration | Windows APIs and WinRT behind interfaces in `Peninsula.Core.Platform` |
| Tests | xunit (C#), Vitest (TypeScript) |
| CI | GitHub Actions (Windows runner for the host, Ubuntu for the UI) |

Why this stack, and why .NET 10 rather than 9, is explained in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Repository layout

```
src/
  Peninsula.Core/              Platform-neutral logic: bridge, settings, widget catalog, platform interfaces
  Peninsula.Platform.Windows/  Windows implementations of those interfaces (autostart, fullscreen detection)
  Peninsula.App/               WPF + WebView2 host: the transparent always-on-top window and tray icon
tests/
  Peninsula.Core.Tests/        xunit tests for Core
ui/                            The island itself (TypeScript + Vite)
docs/                          Architecture decisions and roadmap
```

## Getting started (Windows 10 1809+ or Windows 11)

Prerequisites: the [.NET 10 SDK](https://dotnet.microsoft.com/download), Node.js 22+, and the
[WebView2 runtime](https://developer.microsoft.com/microsoft-edge/webview2/) (already present on Windows 11).

**Run with hot reload** (two terminals):

```powershell
# terminal 1: the UI dev server
cd ui
npm install
npm run dev

# terminal 2: the native host, pointed at the dev server
$env:PENINSULA_UI_URL = "http://localhost:5173/"
dotnet run --project src/Peninsula.App
```

**Run a self-contained build:**

```powershell
cd ui; npm install; npm run build; cd ..
dotnet run --project src/Peninsula.App
```

The host serves the built UI from the `ui` folder next to the executable.

**Work on the UI without Windows:** `npm run dev` also works in any browser. The UI falls back to a
mock bridge, so you can style the island with no native host.

**Tests:**

```powershell
dotnet test
cd ui; npm test
```

## First-run checklist

The WPF host and Windows layer were written without access to a Windows machine, so they have not
been compiled or run yet. On your first build:

1. `dotnet build` and fix anything the compiler reports.
2. `Directory.Packages.props` uses a floating `Microsoft.Web.WebView2` version. Pin it to the version that restored.
3. Both Windows projects have `TreatWarningsAsErrors` turned off. Once they build clean, delete that line.
4. Confirm the island renders on a transparent background. If it appears as a black rectangle, see the
   "Transparent window" note in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).
