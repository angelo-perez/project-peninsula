using System.IO;
using System.Windows;
using Peninsula.Core;
using Peninsula.Core.Settings;
using Peninsula.Platform.Windows;

namespace Peninsula.App;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private System.Windows.Forms.NotifyIcon? _tray;
    private WindowsFullscreenMonitor? _fullscreen;
    private JsonSettingsStore? _settings;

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

        var core = new PeninsulaApp(_settings, new WindowsAutostartService());
        var window = new MainWindow(core, _fullscreen);
        window.Show();

        _fullscreen.Start();
        CreateTrayIcon();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _fullscreen?.Dispose();
        _settings?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    private void CreateTrayIcon()
    {
        var menu = new System.Windows.Forms.ContextMenuStrip();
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
