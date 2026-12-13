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
    private WindowsMediaSessionService? _media;
    private WindowsSpectrumSource? _spectrum;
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
        var core = new PeninsulaApp(_settings, new WindowsAutostartService(), _media, _spectrum, new WindowsAlertSound());
        _core = core;
        _window = new MainWindow(core, _fullscreen);
        _window.Show();
        _ = StartMediaAsync();

        // The hook must be installed on this (UI) thread: it needs this thread's message loop.
        _mouse = new WindowsMouseHook(_window.GetScreenBounds);
        _window.AttachPointerSource(_mouse);
        _mouse.Start();

        _fullscreen.Start();
        CreateTrayIcon();
        RegisterToggleHotkey(settings.ToggleHotkey);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkey?.Dispose();
        _mouse?.Dispose();
        _core?.Spectrum.Dispose();
        _core?.Pomodoro.Dispose();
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

    private void RegisterToggleHotkey(string text)
    {
        _hotkey = new WindowsHotkeyService();
        _hotkey.Pressed += (_, _) => Dispatcher.BeginInvoke(() => _window?.ToggleVisibility());

        if (HotkeyBinding.TryParse(text, out var binding) && _hotkey.TryRegister(binding))
        {
            return;
        }

        // Another app owns the shortcut (or the setting is unusable). The tray menu still works.
        _tray?.ShowBalloonTip(
            6000,
            "Peninsula",
            $"The shortcut {text} is already in use. Use the tray icon to hide or show the island, "
            + "or change \"toggleHotkey\" in settings.json.",
            System.Windows.Forms.ToolTipIcon.Warning);
    }

    private void CreateTrayIcon()
    {
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Hide / Show island", image: null, (_, _) => _window?.ToggleVisibility());
        menu.Items.Add("Settings...", image: null, (_, _) => _window?.ShowSettings());
        menu.Items.Add("Quit Peninsula", image: null, (_, _) => Shutdown());

        _tray = new System.Windows.Forms.NotifyIcon
        {
            Text = "Peninsula",
            Icon = System.Drawing.SystemIcons.Application, // TODO: replace with the real app icon.
            ContextMenuStrip = menu,
            Visible = true,
        };
    }
}
