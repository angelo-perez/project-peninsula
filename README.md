<div align="center">

# Project: Peninsula

**A Dynamic Island for your Windows screen.**<br>
Your music, a focus timer and your copied text in one small glass pill that stays out of your way.

[![Download](https://img.shields.io/badge/Download-latest%20release-2ea44f?style=for-the-badge)](https://github.com/angelo-perez/project-peninsula/releases/latest)

Free and open source · Windows 10 and 11 · No account, no tracking

<img src="docs/images/player.png" width="530" alt="The open island with a music player: cover, controls and progress bar">

</div>

## Cool things it does

### Your music, always in sight

While something plays, the pill shows a spinning cover, the title and artist, and a visualizer that moves with the
sound. Open it to play, pause, skip, seek, shuffle or switch players. It works with anything Windows' media controls
know about: Spotify, YouTube in your browser, media players.

Pick from six visualizer styles and set how hard it reacts.

<p align="center">
  <img src="docs/images/visualizers.png" width="530" alt="Six visualizer styles and a sensitivity slider">
</p>

### A focus timer beside your music

A Pomodoro timer with your own focus and break lengths. A soft chime and a glow tell you when a period ends. With
music playing, the timer sits in its own little pill, so you see both.

<p align="center">
  <img src="docs/images/music-and-timer.png" width="373" alt="The music pill with a timer pill beside it">
</p>
<p align="center">
  <img src="docs/images/timer.png" width="530" alt="The timer page with focus and break lengths">
</p>

### Clipboard history, only if you want it

Turn on **Clipboard** in Settings, then click something you copied earlier to paste it again. Pin the things you reuse.
It is off until you turn it on, stays in memory only, and skips what password managers mark as sensitive.

<p align="center">
  <img src="docs/images/clipboard.png" width="530" alt="A list of recently copied text">
</p>

### Make it yours

- **Five pill layouts,** from the full title to just the disc.
- **Three looks** (Capsule, Notch, Rounded) and **three sizes** (Small, Normal, Large).
- **Put it where you like:** top or bottom of any screen, left, middle or right.
- **Your own keyboard shortcuts.**

<p align="center">
  <img src="docs/images/layouts.png" width="708" alt="The Full, Mini, Circle, Disc and Wave pill layouts">
</p>

<p align="center"><sub>Screenshots use a made-up track.</sub></p>

## Your first minute

1. Download `Peninsula-Setup-<version>-win-x64.exe` from the
   [latest release](https://github.com/angelo-perez/project-peninsula/releases/latest) and run it. It needs no
   administrator rights.
2. Windows may warn about an **unknown publisher**, because the app is not signed yet. Choose **More info**, then
   **Run anyway**.
3. A short tour starts on the pill and moves on as you try each control.

<p align="center">
  <img src="docs/images/welcome.png" width="320" alt="The pill greeting a new user: Hi! Middle-click me">
</p>

### Controls

| Do this | To get this |
| --- | --- |
| **Middle-click** the pill | Open or close the panel |
| **Hold the middle button** and drag | Move it; outlines show where it can go |
| **Scroll** over the open panel | Change page |
| **Click anywhere else** | Close the panel |
| **`Win+Alt+P`** | Hide or show the island |
| **`Win+Alt+O`** | Open or close the panel |
| **Tray icon** | Settings, Show tour, updates, Quit |

Forgot one? The **Help** page, the last one in the panel, lists them. Change shortcuts on the **Shortcuts** page;
combinations that would break Windows or your other apps are refused.

## What to expect

- **It is an early version,** made by one person. Expect some rough edges, and please
  [say what you find](https://github.com/angelo-perez/project-peninsula/issues).
- **Clicks pass through the closed pill on purpose,** so it never covers a browser tab or a button. Left and right
  clicks go to the app behind. That is why it opens with a middle click.
- **A mouse with a middle button works best.** On a touchpad without one you can still open it with `Win+Alt+O`, but
  you cannot drag it.
- **Windows only:** Windows 10 (1809 or later) or Windows 11, 64-bit. It needs Microsoft's WebView2 runtime, which
  current Windows already has; the installer tells you if it is missing.
- **It tucks away over fullscreen apps and games,** though this has not been tried on many setups.
- **Clipboard history** cannot paste into apps running as administrator, and is forgotten when you quit.
- **More is planned,** such as notifications, a volume mixer and notes. See the [roadmap](docs/ROADMAP.md).

## Privacy

Everything stays on your PC: no account, no telemetry. Settings are in `%APPDATA%\Peninsula`.

- **The network** is used only for updates, when you turn on **Check for updates once a day**, press **Check now** or
  install an update. The check asks `api.github.com` for this repository's latest release, with no identifier and no
  settings. Automatic checks are off by default.
- **Sound.** While music shows, the visualizer listens to what your speakers play (not your microphone), turns it into
  a few loudness levels and throws it away. To turn it off, set `"audioVisualizer": false` in the
  [settings file](docs/DEVELOPMENT.md#settings-file).
- **Clipboard history** is off until you enable it, keeps the last 25 items and up to 10 pins in memory only, and
  writes nothing to disk.
- **Mouse.** To notice a middle click on a pill that lets clicks through, it installs a
  [mouse hook](src/Peninsula.Platform.Windows/WindowsMouseHook.cs). It records and stores nothing.
- **Keyboard.** Only while you record a shortcut (up to 8 seconds) does it
  [listen to keys](src/Peninsula.Platform.Windows/WindowsShortcutRecorder.cs), and it keeps only the final
  combination.

Some security tools flag any mouse or keyboard hook, which is why the code is linked here.

## Updating and removing

Open the **Updates** page and press **Check now**, then **Install and restart**. Your settings stay. The download is
checked against the release's `SHA256SUMS` before it runs. Versions older than 0.3.0 need one manual reinstall.

To remove it, uninstall it from Windows' Apps list.

## Something not working?

- **Clicks seem blocked at the top of the screen.** Another overlay app may sit in the same spot. Quit it and try
  again.
- **`Win+Alt+P` does nothing.** Another app owns it. Pick another on the Shortcuts page, or use the tray icon.
- **A widget is missing.** Turn it on in **Settings** (the gear page).
- **The timer is silent.** The chime plays on your default sound device; check its volume and the bell button on the
  timer page.

## For developers

C# on .NET 10, with an interface written in TypeScript and shown in WebView2.

- [Build, test and release](docs/DEVELOPMENT.md)
- [Architecture and design decisions](docs/ARCHITECTURE.md)
- [Roadmap](docs/ROADMAP.md)

Issues and ideas are welcome. Please open an issue before a bigger change.

## About

Peninsula is inspired by the idea behind [Navisle](https://navisle.com/). It is an independent implementation: no
Navisle code, artwork or branding is used.

## License

Peninsula is released under the [MIT License](LICENSE).

## Code signing policy

Free code signing is provided by [SignPath.io](https://signpath.io), with a certificate from the
[SignPath Foundation](https://signpath.org). Release files are built from this repository by GitHub Actions
(`.github/workflows/release.yml`) and signed only for tagged releases that the maintainer approves.

- Maintainer, committer and approver: [Angelo Perez](https://github.com/angelo-perez).
- Privacy: Peninsula will not transfer any information to other networked systems unless you ask it to, by turning on
  update checks or checking for and installing an update. See [Privacy](#privacy).

Until the signing is set up, releases are unsigned and Windows SmartScreen may warn about an unknown publisher.
See [docs/SIGNING.md](docs/SIGNING.md).
