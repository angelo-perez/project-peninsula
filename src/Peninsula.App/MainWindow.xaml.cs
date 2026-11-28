using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Peninsula.Core;
using Peninsula.Core.Bridge;
using Peninsula.Core.Platform;

namespace Peninsula.App;

/// <summary>
/// A borderless, always-on-top, non-activating window at the top centre of the primary screen that
/// hosts the TypeScript island UI in WebView2 and relays messages to <see cref="PeninsulaApp"/>.
/// </summary>
public partial class MainWindow : Window
{
    private const double TopMargin = 8;
    private const string VirtualHost = "peninsula.app";

    private readonly PeninsulaApp _core;
    private readonly IFullscreenMonitor _fullscreen;
    private readonly DispatcherTimer _pointerWatch = new() { Interval = TimeSpan.FromMilliseconds(50) };

    public MainWindow(PeninsulaApp core, IFullscreenMonitor fullscreen)
    {
        _core = core;
        _fullscreen = fullscreen;

        InitializeComponent();

        // Window-specific handlers live here because they need the window; everything else is in Core.
        _core.Router.Register("island.setSize", SetSize);
        _core.Router.Register("island.watchPointer", WatchPointer);
        _pointerWatch.Tick += OnPointerWatchTick;

        SourceInitialized += OnSourceInitialized;
        Loaded += async (_, _) => await InitializeWebViewAsync();
        Closed += (_, _) => _fullscreen.FullscreenChanged -= OnFullscreenChanged;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GwlExStyle);
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GwlExStyle,
            style | NativeMethods.WsExToolWindow | NativeMethods.WsExNoActivate);

        PositionAtTopCenter();
    }

    private void PositionAtTopCenter()
    {
        Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
        Top = TopMargin;
    }

    private object? SetSize(JsonElement? payload)
    {
        if (payload is not { } size)
        {
            throw new ArgumentException("island.setSize requires { width, height }.");
        }

        Width = Math.Clamp(size.GetProperty("width").GetDouble(), 64, 900);
        Height = Math.Clamp(size.GetProperty("height").GetDouble(), 24, 700);
        PositionAtTopCenter();
        return null;
    }

    /// <summary>
    /// WebView2 does not reliably report the pointer leaving this non-activating window, so the page
    /// asks us to watch the cursor while it is hovered. Polling only runs while hovered, so idle cost is zero.
    /// </summary>
    private object? WatchPointer(JsonElement? payload)
    {
        _pointerWatch.Start();
        return null;
    }

    private void OnPointerWatchTick(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0
            || !NativeMethods.GetCursorPos(out var cursor)
            || !NativeMethods.GetWindowRect(hwnd, out var rect))
        {
            return;
        }

        var inside = cursor.X >= rect.Left && cursor.X < rect.Right
            && cursor.Y >= rect.Top && cursor.Y < rect.Bottom;
        if (inside)
        {
            return;
        }

        _pointerWatch.Stop();
        WebView.CoreWebView2?.PostWebMessageAsJson(BridgeRouter.CreateEvent("host.pointerLeft", null));
    }

    private async Task InitializeWebViewAsync()
    {
        var userData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Peninsula", "WebView2");
        var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: userData);
        await WebView.EnsureCoreWebView2Async(environment);

        WebView.DefaultBackgroundColor = System.Drawing.Color.Transparent;

        var settings = WebView.CoreWebView2.Settings;
        settings.AreDefaultContextMenusEnabled = false;
        settings.IsStatusBarEnabled = false;
        settings.IsZoomControlEnabled = false;
#if DEBUG
        settings.AreDevToolsEnabled = true;
#else
        settings.AreDevToolsEnabled = false;
#endif

        WebView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
        _fullscreen.FullscreenChanged += OnFullscreenChanged;

        Navigate();
    }

    /// <summary>
    /// Dev: set PENINSULA_UI_URL (for example http://localhost:5173/) to use the Vite dev server with hot reload.
    /// Otherwise the built UI in the "ui" folder next to the exe is served from a virtual host.
    /// </summary>
    private void Navigate()
    {
        var devUrl = Environment.GetEnvironmentVariable("PENINSULA_UI_URL");
        if (!string.IsNullOrWhiteSpace(devUrl))
        {
            WebView.CoreWebView2.Navigate(devUrl);
            return;
        }

        var uiFolder = Path.Combine(AppContext.BaseDirectory, "ui");
        if (!File.Exists(Path.Combine(uiFolder, "index.html")))
        {
            WebView.NavigateToString(
                "<body style='font:13px sans-serif;color:#fff;background:#000;padding:8px'>" +
                "UI not built. Run <code>npm run build</code> in /ui, or set PENINSULA_UI_URL.</body>");
            return;
        }

        WebView.CoreWebView2.SetVirtualHostNameToFolderMapping(
            VirtualHost, uiFolder, CoreWebView2HostResourceAccessKind.Allow);
        WebView.CoreWebView2.Navigate($"https://{VirtualHost}/index.html");
    }

    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            var response = await _core.Router.HandleAsync(e.WebMessageAsJson);
            if (response is not null)
            {
                WebView.CoreWebView2.PostWebMessageAsJson(response);
            }
        }
        catch (Exception ex)
        {
            // async void must never throw; a bridge failure should not take the island down.
            System.Diagnostics.Debug.WriteLine($"Bridge error: {ex}");
        }
    }

    private void OnFullscreenChanged(object? sender, bool active) =>
        Dispatcher.InvokeAsync(() => WebView.CoreWebView2?.PostWebMessageAsJson(
            BridgeRouter.CreateEvent("host.fullscreenChanged", new { active })));
}
