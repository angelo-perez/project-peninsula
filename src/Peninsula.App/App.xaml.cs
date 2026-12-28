using System.IO;
using System.Windows;
using Peninsula.Core;
using Peninsula.Core.Input;
using Peninsula.Core.Settings;
using Peninsula.Platform.Windows;

namespace Peninsula.App;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private System.Windows.Forms.NotifyIcon? _tray;
    private WindowsFullscreenMonitor? _fullscreen;
    private JsonSettingsStore? _settings;
    private MainWindow? _window;
    private WindowsMouseHook? _mouse;
    private WindowsHotkeyService? _hotkey;
    private WindowsShortcutRecorder? _recorder;
    private WindowsMediaSessionService? _media;
    private WindowsSpectrumSource? _spectrum;
    private WindowsUpdatePlatform? _updates;
    private WindowsClipboardSource? _clipboard;
    private PeninsulaApp? _core;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // One island is enough: a second launch just exits.
        _singleInstance = new Mutex(initiallyOwned: true, @"Local\Peninsula.SingleInstance", out var isFirstInstance);
        if (!isFirstInstance)
        {
            Shutdown();
            return;
        }

        var settingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Peninsula", "settings.json");
        _settings = new JsonSettingsStore(settingsPath);
        _fullscreen = new WindowsFullscreenMonitor();

        // A tiny file read once at startup; Task.Run keeps it off the WPF synchronization context.
        var settings = Task.Run(() => _settings.LoadAsync()).GetAwaiter().GetResult();

        _media = new WindowsMediaSessionService();
        _spectrum = new WindowsSpectrumSource();
        _updates = new WindowsUpdatePlatform(() => Dispatcher.BeginInvoke(() => Shutdown()));
        _clipboard = new WindowsClipboardSource();
        _hotkey = new WindowsHotkeyService();
        _recorder = new WindowsShortcutRecorder();
        var core = new PeninsulaApp(
            _settings, new WindowsAutostartService(), _media, _spectrum, new WindowsAlertSound(), _updates,
            _clipboard, _hotkey, _recorder, new WindowsMonitorProvider());
        core.Placement.Apply(settings.Placement); // before the window exists, so it opens in its slot
        core.Appearance.Apply(settings.Appearance);
        _core = core;
        _window = new MainWindow(core, _fullscreen);
        _window.Show();
        _core.Updates.Start(); // checks only if the user turned update checks on
        _core.ApplyClipboardSetting(settings); // records copied text only if the user turned the Clipboard widget on
        _ = StartMediaAsync();

        // The hook must be installed on this (UI) thread: it needs this thread's message loop.
        _mouse = new WindowsMouseHook(_window.GetScreenBounds);
        _window.AttachPointerSource(_mouse);
        _mouse.Start();

        _fullscreen.Start();
        CreateTrayIcon();
        ApplyShortcuts(settings);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _recorder?.Dispose();
        _core?.Shortcuts.Dispose();
        _hotkey?.Dispose();
        _mouse?.Dispose();
        _core?.Spectrum.Dispose();
        _core?.Pomodoro.Dispose();
        _core?.Updates.Dispose();
        _core?.Clipboard.Dispose();
        _clipboard?.Dispose();
        _updates?.Dispose();
        _spectrum?.Dispose();
        _media?.Dispose();
        _tray?.Dispose();
        _fullscreen?.Dispose();
        _settings?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    /// <summary>Connects to Windows media sessions. A failure only means the Now Playing widget stays empty.</summary>
    private async Task StartMediaAsync()
    {
        try
        {
            await _media!.StartAsync();
        }
#pragma warning disable CA1031 // The island must keep running without media access.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            System.Diagnostics.Debug.WriteLine($"Media sessions unavailable: {ex}");
        }
    }

    /// <summary>
    /// Registers the saved shortcuts. A shortcut the safety rules now refuse (an old "toggleHotkey" such as Ctrl+Shift+Space) goes
    /// back to its default so the island can always be shown; one that another app owns is kept and reported. The tray menu
    /// still works either way.
    /// </summary>
    private void ApplyShortcuts(AppSettings settings)
    {
        var shortcuts = _core!.Shortcuts;
        _core.ApplyShortcutSettings(settings);

        var notes = new List<string>();
        var reset = new List<string>();
        foreach (var state in shortcuts.States)
        {
            if (state.Status == ShortcutStatus.Refused && state.DefaultBinding is not null)
            {
                notes.Add($"{state.Name}: {state.Binding} is not allowed ({state.Message}) so {state.DefaultBinding} is used.");
                reset.Add(state.Id);
            }
            else if (state.Status == ShortcutStatus.InUse)
            {
                notes.Add($"{state.Name}: {state.Message}");
            }
        }

        if (reset.Count > 0)
        {
            var kept = settings.Shortcuts.Where(pair => !reset.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value);
            shortcuts.Apply(kept);
            _ = Task.Run(() => _settings!.SaveAsync(settings with { Shortcuts = kept }));
        }

        if (notes.Count > 0)
        {
            _tray?.ShowBalloonTip(
                8000,
                "Peninsula",
                string.Join(Environment.NewLine, notes) + Environment.NewLine + "Change shortcuts on the island's Shortcuts page.",
                System.Windows.Forms.ToolTipIcon.Warning);
        }
    }

    /// <summary>The app icon from the assembly's resources (the generic application icon if it cannot be read).</summary>
    private static System.Drawing.Icon LoadTrayIcon()
    {
        try
        {
            var stream = GetResourceStream(new Uri("pack://application:,,,/Assets/peninsula.ico"))?.Stream;
            if (stream is not null)
            {
                using (stream)
                {
                    return new System.Drawing.Icon(stream);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UriFormatException)
        {
            // Fall through: a missing icon must not stop the app from starting.
        }

        return System.Drawing.SystemIcons.Application;
    }

    private void CreateTrayIcon()
    {
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Hide / Show island", image: null, (_, _) => _window?.ToggleVisibility());
        menu.Items.Add("Settings...", image: null, (_, _) => _window?.ShowSettings());
        menu.Items.Add("Show tour", image: null, (_, _) => _window?.ShowTour());
        menu.Items.Add("Check for updates...", image: null, (_, _) => _window?.ShowUpdates());
        menu.Items.Add("Quit Peninsula", image: null, (_, _) => Shutdown());

        _tray = new System.Windows.Forms.NotifyIcon
        {
            Text = "Peninsula",
            Icon = LoadTrayIcon(),
            ContextMenuStrip = menu,
            Visible = true,
        };
    }
}
