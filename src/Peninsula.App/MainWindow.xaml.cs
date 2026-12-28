using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Peninsula.Core;
using Peninsula.Core.Bridge;
using Peninsula.Core.Clipboard;
using Peninsula.Core.Input;
using Peninsula.Core.Media;
using Peninsula.Core.Placement;
using Peninsula.Core.Platform;
using Peninsula.Core.Pomodoro;
using Peninsula.Core.Updates;

namespace Peninsula.App;

/// <summary>
/// A borderless, always-on-top, non-activating window, locked to a screen slot (see <see cref="PlacementService"/>), that
/// hosts the TypeScript island UI in WebView2 and relays messages to <see cref="PeninsulaApp"/>.
/// </summary>
public partial class MainWindow : Window
{
    private const string VirtualHost = "peninsula.app";
    private static readonly TimeSpan GlideTime = TimeSpan.FromMilliseconds(200);

    /// <summary>A window on its way into a slot, in physical pixels.</summary>
    private sealed record Glide(nint Window, (int X, int Y) From, (int X, int Y) To, Stopwatch Clock);

    private readonly PeninsulaApp _core;
    private readonly IFullscreenMonitor _fullscreen;
    private IPointerGestureSource? _pointer;
    private double _pillWidth, _pillHeight;     // the island as the page draws it (page pixels: DIPs at normal size)
    private double _windowWidth, _windowHeight; // the window, also in page pixels: the largest pill seen so far, never shrinks
    private bool _clickThrough = true; // starts click-through: only the expanded island takes real clicks
    private float[]? _latestBands;
    private int _spectrumPosting;
    private readonly DispatcherTimer _screensChanged; // screen and taskbar changes arrive in bursts
    private Point? _grab;          // set while the island is dragged: where the pointer holds the window (DIPs)
    private ScreenPoint _dragAt;   // the pointer's latest position during a drag
    private bool _dragQueued;
    private IReadOnlyList<MonitorInfo> _dragMonitors = []; // the screens, read once per drag
    private readonly SlotOverlay _outlines = new();         // where the island can be dropped, shown while dragging
    private Glide? _glide;                                  // set while a dropped island slides into its slot

    public MainWindow(PeninsulaApp core, IFullscreenMonitor fullscreen)
    {
        _core = core;
        _fullscreen = fullscreen;

        InitializeComponent();

        // Window-specific handlers live here because they need the window; everything else is in Core.
        _core.Router.Register("island.setSize", SetSize);
        _core.Router.Register("island.setInteractive", SetInteractive);

        _screensChanged = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _screensChanged.Tick += (_, _) =>
        {
            _screensChanged.Stop();
            _core.Placement.RefreshMonitors();
        };
        _core.Placement.Changed += OnPlacementChanged;
        _core.Appearance.Changed += OnAppearanceChanged;
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(ApplyPlacement);

        SourceInitialized += OnSourceInitialized;
        Loaded += async (_, _) => await InitializeWebViewAsync();
        _core.Media.Changed += OnMediaChanged;
        _core.Spectrum.Frame += OnSpectrumFrame;
        _core.Spectrum.AvailabilityChanged += OnSpectrumAvailabilityChanged;
        _core.Pomodoro.Changed += OnPomodoroChanged;
        _core.Pomodoro.Completed += OnPomodoroCompleted;
        _core.Updates.Changed += OnUpdateChanged;
        _core.Clipboard.Changed += OnClipboardChanged;
        _core.Shortcuts.Changed += OnShortcutsChanged;
        _core.Shortcuts.ActionTriggered += (_, action) => Dispatcher.BeginInvoke(() => RunShortcut(action));
        Closed += (_, _) =>
        {
            _screensChanged.Stop();
            StopGlide();
            _outlines.Close();
            _core.Placement.Changed -= OnPlacementChanged;
            _core.Appearance.Changed -= OnAppearanceChanged;
            _core.Clipboard.Changed -= OnClipboardChanged;
            _fullscreen.FullscreenChanged -= OnFullscreenChanged;
            _core.Media.Changed -= OnMediaChanged;
            _core.Spectrum.Frame -= OnSpectrumFrame;
            _core.Spectrum.AvailabilityChanged -= OnSpectrumAvailabilityChanged;
            _core.Pomodoro.Changed -= OnPomodoroChanged;
            _core.Pomodoro.Completed -= OnPomodoroCompleted;
            _core.Updates.Changed -= OnUpdateChanged;
            _core.Shortcuts.Changed -= OnShortcutsChanged;
        };
    }

    /// <summary>Raised on the clipboard thread (a copy) or a bridge thread (a click); the state is read and posted on the UI thread.</summary>
    private void OnClipboardChanged(object? sender, EventArgs e) =>
        Dispatcher.InvokeAsync(() => WebView.CoreWebView2?.PostWebMessageAsJson(ClipboardBridge.CreateChangedEvent(_core.Clipboard.State)));

    /// <summary>Raised by the update service on whichever thread is checking or downloading.</summary>
    private void OnUpdateChanged(object? sender, UpdateState state) =>
        Dispatcher.InvokeAsync(() => WebView.CoreWebView2?.PostWebMessageAsJson(UpdateBridge.CreateChangedEvent(state)));

    /// <summary>Raised on whichever thread changed the timer (a bridge request or the timer thread); posting needs the UI thread.</summary>
    private void OnPomodoroChanged(object? sender, PomodoroState state) =>
        Dispatcher.InvokeAsync(() => WebView.CoreWebView2?.PostWebMessageAsJson(PomodoroBridge.CreateChangedEvent(state)));

    private void OnPomodoroCompleted(object? sender, PomodoroCompleted completed) =>
        Dispatcher.InvokeAsync(() => WebView.CoreWebView2?.PostWebMessageAsJson(PomodoroBridge.CreateCompletedEvent(completed)));

    /// <summary>Raised on a thread-pool thread by the media service; the web message must go out on the UI thread.</summary>
    private void OnMediaChanged(object? sender, MediaState? state) =>
        Dispatcher.InvokeAsync(() => WebView.CoreWebView2?.PostWebMessageAsJson(MediaBridge.CreateChangedEvent(state)));

    /// <summary>
    /// About 30 frames a second from the audio thread. Only the newest frame matters, so if the UI thread has not
    /// delivered the previous one yet this one replaces it instead of queueing behind it.
    /// </summary>
    private void OnSpectrumFrame(object? sender, float[] bands)
    {
        Volatile.Write(ref _latestBands, bands);
        if (Interlocked.Exchange(ref _spectrumPosting, 1) == 1)
        {
            return;
        }

        Dispatcher.InvokeAsync(() =>
        {
            Volatile.Write(ref _spectrumPosting, 0);
            if (Volatile.Read(ref _latestBands) is { } latest)
            {
                WebView.CoreWebView2?.PostWebMessageAsJson(SpectrumBridge.CreateFrameEvent(latest));
            }
        });
    }

    private void OnSpectrumAvailabilityChanged(object? sender, bool available) =>
        Dispatcher.InvokeAsync(() => WebView.CoreWebView2?.PostWebMessageAsJson(SpectrumBridge.CreateStatusEvent(available)));

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        ApplyExtendedStyle();
        ApplyPlacement();
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(OnWindowMessage);
        // WPF caches window styles and rewrites them while it finishes showing the window, which can
        // silently drop WS_EX_TRANSPARENT. Re-assert ours once it is done.
        ContentRendered += (_, _) => ApplyExtendedStyle();
    }

    /// <summary>A screen was plugged in or out, changed resolution or scale, or the taskbar moved.</summary>
    private nint OnWindowMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == NativeMethods.WmDisplayChange
            || (message == NativeMethods.WmSettingChange && wParam == NativeMethods.SpiSetWorkArea))
        {
            _screensChanged.Stop();
            _screensChanged.Start();
        }

        return 0;
    }

    /// <summary>
    /// Sets the tool-window / no-activate styles and click-through according to <see cref="_clickThrough"/>.
    /// Idempotent and cheap, so it is safe to call whenever something might have reset the style.
    /// </summary>
    private void ApplyExtendedStyle() =>
        NativeMethods.ApplyOverlayStyle(new WindowInteropHelper(this).Handle, _clickThrough);

    /// <summary>Wires the global click source: middle click toggles, middle drag moves, outside clicks dismiss.</summary>
    public void AttachPointerSource(IPointerGestureSource source)
    {
        _pointer = source;
        source.ToggleRequested += (_, _) => Dispatcher.BeginInvoke(() => PostEvent("host.toggleRequested"));
        source.DismissRequested += (_, _) => Dispatcher.BeginInvoke(() => PostEvent("host.dismissRequested"));
        source.DragStarted += OnDragStarted;
        source.DragMoved += OnDragMoved;
        source.DragEnded += OnDragEnded;
    }

    /// <summary>Remembers where on the window the drag took hold, in DIPs so it survives a change of scale.</summary>
    private void OnDragStarted(object? sender, ScreenPoint press)
    {
        StopGlide(); // caught again on its way into a slot
        _dragMonitors = [];
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0 || !NativeMethods.GetWindowRect(hwnd, out var rect))
        {
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        _grab = new Point((press.X - rect.Left) / dpi.DpiScaleX, (press.Y - rect.Top) / dpi.DpiScaleY);
    }

    /// <summary>
    /// Called from inside the mouse hook, which must return quickly, so the move itself is queued. Only the newest position
    /// matters: moves that arrive before it has run replace it.
    /// </summary>
    private void OnDragMoved(object? sender, ScreenPoint at)
    {
        _dragAt = at;
        if (_dragQueued)
        {
            return;
        }

        _dragQueued = true;
        Dispatcher.BeginInvoke(FollowPointer);
    }

    private void FollowPointer()
    {
        _dragQueued = false;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (_grab is not { } grab || hwnd == 0)
        {
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        NativeMethods.MoveWindow(
            hwnd, _dragAt.X - (int)Math.Round(grab.X * dpi.DpiScaleX), _dragAt.Y - (int)Math.Round(grab.Y * dpi.DpiScaleY));

        if (!IsVisible)
        {
            return;
        }

        if (_dragMonitors.Count == 0)
        {
            _dragMonitors = _core.Placement.Monitors;
        }

        if (_outlines.Show(_dragMonitors, _dragAt, _pillWidth * Zoom, _pillHeight * Zoom, _core.Appearance.Current))
        {
            NativeMethods.RaiseTopmost(hwnd); // the island stays above the outlines that just appeared
        }
    }

    /// <summary>Queued like the moves, so that it runs after the last of them.</summary>
    private void OnDragEnded(object? sender, ScreenPoint at) => Dispatcher.BeginInvoke(() => DropAt(at));

    private void DropAt(ScreenPoint at)
    {
        _outlines.Hide();

        // Where the pill is on screen right now, read before the slot (and with it the pill's side of the window) changes.
        var hwnd = new WindowInteropHelper(this).Handle;
        var found = NativeMethods.GetWindowRect(hwnd, out var rect);
        var pill = found ? PillIn(rect) : default;

        _grab = null;
        _ = _core.DropIslandAsync(at); // picks the slot at once, saves in the background
        PostEvent("host.islandDropped"); // the welcome tour waits for this

        // ApplyPlacement also runs when the slot is the one it was in, or the window would stay where it was let go.
        if (!found || !IsVisible || !SystemParameters.ClientAreaAnimation || !StartGlide(hwnd, rect, pill))
        {
            ApplyPlacement();
        }
    }

    /// <summary>
    /// Slides the window into its slot. Returns false when it cannot (the slot is on a screen the window is not on yet), and
    /// the window should jump instead.
    /// </summary>
    private bool StartGlide(nint hwnd, NativeMethods.NativeRect rect, ScreenRect pill)
    {
        if (_core.Placement.Monitor is not { } monitor
            || !monitor.Bounds.Contains((rect.Left + rect.Right) / 2, (rect.Top + rect.Bottom) / 2))
        {
            return false;
        }

        var (width, height) = (rect.Right - rect.Left, rect.Bottom - rect.Top);
        var from = PlacementCalculator.OriginKeeping(pill, width, height, _core.Placement.Current);
        var to = SlotOrigin(monitor, width, height);

        // The page changes the side it draws the pill on while the window shifts the other way, so the pill stays put.
        PostPlacement();
        NativeMethods.MoveWindow(hwnd, from.X, from.Y);

        _glide = new Glide(hwnd, from, to, Stopwatch.StartNew());
        CompositionTarget.Rendering += OnGlideFrame;
        return true;
    }

    private void OnGlideFrame(object? sender, EventArgs e)
    {
        if (_glide is not { } glide)
        {
            return;
        }

        var progress = Math.Min(1, glide.Clock.Elapsed / GlideTime);
        var eased = 1 - Math.Pow(1 - progress, 3); // fast at first, settling gently
        NativeMethods.MoveWindow(
            glide.Window,
            glide.From.X + (int)Math.Round((glide.To.X - glide.From.X) * eased),
            glide.From.Y + (int)Math.Round((glide.To.Y - glide.From.Y) * eased));

        if (progress >= 1)
        {
            StopGlide();
            ApplyPlacement(); // in case the pill or the screens changed on the way
        }
    }

    private void StopGlide()
    {
        if (_glide is not null)
        {
            CompositionTarget.Rendering -= OnGlideFrame;
            _glide = null;
        }
    }

    /// <summary>The window rectangle in screen pixels, or empty while hidden (so the mouse hook ignores it).</summary>
    public ScreenRect GetScreenBounds()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (!IsVisible || hwnd == 0 || _pillWidth <= 0 || !NativeMethods.GetWindowRect(hwnd, out var rect))
        {
            return default;
        }

        return PillIn(rect);
    }

    /// <summary>
    /// Where the pill is inside a window at <paramref name="rect"/>. The window is larger than the pill (it is sized once, for
    /// the expanded island), and the page draws the pill against the side of the window that faces the slot.
    /// </summary>
    private ScreenRect PillIn(NativeMethods.NativeRect rect)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        return PlacementCalculator.PillRect(
            new ScreenRect(rect.Left, rect.Top, rect.Right, rect.Bottom),
            (int)Math.Round(_pillWidth * Zoom * dpi.DpiScaleX),
            (int)Math.Round(_pillHeight * Zoom * dpi.DpiScaleY),
            _core.Placement.Current);
    }

    /// <summary>Hides the island completely, or brings it back as a compact pill.</summary>
    public void ToggleVisibility()
    {
        if (IsVisible)
        {
            // Tell the page to fold up so it is compact next time, and stop accepting clicks right away.
            SetClickThrough(true);
            PostEvent("host.dismissRequested");
            _outlines.Hide();
            Hide();
            _core.Spectrum.SetHostVisible(false); // nobody can see the bars: stop listening to the audio
            PostEvent("host.visibilityChanged", new { visible = false });
        }
        else
        {
            Show();
            ApplyPlacement();
            ApplyExtendedStyle();
            _core.Spectrum.SetHostVisible(true);
            PostEvent("host.visibilityChanged", new { visible = true });
        }
    }

    /// <summary>Shows the island if it is hidden and opens it on its Settings page (the tray's "Settings...").</summary>
    public void ShowSettings()
    {
        ShowIfHidden();
        PostEvent("host.openSettings");
    }

    /// <summary>Shows the island if it is hidden and opens it on its Updates page (the tray's "Check for updates...").</summary>
    public void ShowUpdates()
    {
        ShowIfHidden();
        PostEvent("host.openUpdates");
    }

    /// <summary>Shows the island if it is hidden and starts the welcome tour over (the tray's "Show tour").</summary>
    public void ShowTour()
    {
        ShowIfHidden();
        PostEvent("host.openTour");
    }

    private void ShowIfHidden()
    {
        if (!IsVisible)
        {
            ToggleVisibility();
        }
    }

    /// <summary>
    /// Carries out a keyboard shortcut that needs the window. Must run on the UI thread. The timer shortcut is handled in
    /// Core (it needs no window), so it is not listed here.
    /// </summary>
    public void RunShortcut(string actionId)
    {
        switch (actionId)
        {
            case ShortcutCatalog.ToggleVisibility:
                ToggleVisibility();
                break;
            case ShortcutCatalog.ToggleExpanded:
                ShowIfHidden();
                PostEvent("host.toggleRequested");
                break;
            case ShortcutCatalog.NextPage:
            case ShortcutCatalog.PreviousPage:
                ShowIfHidden();
                PostEvent("host.pageRequested", new { delta = actionId == ShortcutCatalog.NextPage ? 1 : -1 });
                break;
            default:
                if (ShortcutCatalog.WidgetOf(actionId) is { } widgetId)
                {
                    ShowIfHidden();
                    PostEvent("host.openPage", new { id = widgetId });
                }

                break;
        }
    }

    /// <summary>Raised by the shortcut manager on whichever thread changed a shortcut; posting needs the UI thread.</summary>
    private void OnShortcutsChanged(object? sender, EventArgs e) =>
        Dispatcher.InvokeAsync(() => WebView.CoreWebView2?.PostWebMessageAsJson(
            ShortcutBridge.CreateChangedEvent(_core.Shortcuts, _core.ShortcutRecorder)));

    private void SetClickThrough(bool clickThrough)
    {
        _clickThrough = clickThrough;
        ApplyExtendedStyle();

        if (_pointer is not null)
        {
            _pointer.IsInteractive = !clickThrough;
        }
    }

    private void PostEvent(string channel) =>
        WebView.CoreWebView2?.PostWebMessageAsJson(BridgeRouter.CreateEvent(channel));

    private void PostEvent(string channel, object payload) =>
        WebView.CoreWebView2?.PostWebMessageAsJson(BridgeRouter.CreateEvent(channel, payload));

    /// <summary>
    /// Moves the window into its slot. Works in physical pixels through <c>SetWindowPos</c>, because WPF's <c>Left</c> and
    /// <c>Top</c> are unreliable across screens with different scaling.
    /// </summary>
    private void ApplyPlacement()
    {
        // While the island is being dragged the pointer decides where it is, and a glide runs its own course: a change of scale
        // or of the pill's size on the way must not snap it anywhere.
        var hwnd = new WindowInteropHelper(this).Handle;
        if (_grab is not null || _glide is not null || hwnd == 0 || _core.Placement.Monitor is not { } monitor
            || !NativeMethods.GetWindowRect(hwnd, out var rect))
        {
            return;
        }

        // Coming from another screen, go to the middle of the new one first: WPF then resizes the window to that screen's
        // scale, and the slot is worked out from the size the window really has there.
        if (!monitor.Bounds.Contains((rect.Left + rect.Right) / 2, (rect.Top + rect.Bottom) / 2))
        {
            NativeMethods.MoveWindow(hwnd, (monitor.WorkArea.Left + monitor.WorkArea.Right) / 2, (monitor.WorkArea.Top + monitor.WorkArea.Bottom) / 2);
            if (!NativeMethods.GetWindowRect(hwnd, out rect))
            {
                return;
            }
        }

        var (x, y) = SlotOrigin(monitor, rect.Right - rect.Left, rect.Bottom - rect.Top);
        if (x != rect.Left || y != rect.Top)
        {
            NativeMethods.MoveWindow(hwnd, x, y);
        }
    }

    /// <summary>Where a window of this size goes in the current slot: a notch touches the screen edge.</summary>
    private (int X, int Y) SlotOrigin(MonitorInfo monitor, int width, int height) =>
        PlacementCalculator.WindowOrigin(
            monitor, width, height, _core.Placement.Current, _core.Appearance.Current.JoinsEdge());

    /// <summary>How much the chosen size enlarges the page: page pixels times this are DIPs.</summary>
    private double Zoom => _core.Appearance.Current.Scale();

    /// <summary>The look or size changed (raised on any thread): the page draws the look, the window follows both.</summary>
    private void OnAppearanceChanged(object? sender, EventArgs e) =>
        Dispatcher.InvokeAsync(() =>
        {
            WebView.ZoomFactor = Zoom;
            SizeWindow();
            ApplyPlacement();
        });

    /// <summary>
    /// The window at the chosen size. Rounded up, so that the zoomed page is never a fraction of a pixel smaller than the
    /// island it draws.
    /// </summary>
    private void SizeWindow()
    {
        if (_windowWidth <= 0)
        {
            return; // the page has not said how big it is yet
        }

        Width = Math.Ceiling(_windowWidth * Zoom);
        Height = Math.Ceiling(_windowHeight * Zoom);
    }

    /// <summary>The slot or the screens changed (raised on any thread): move, tell the page, and look at fullscreen again.</summary>
    private void OnPlacementChanged(object? sender, EventArgs e) =>
        Dispatcher.InvokeAsync(() =>
        {
            ApplyPlacement();
            PostPlacement();
            PostFullscreen();
        });

    private void PostPlacement() =>
        WebView.CoreWebView2?.PostWebMessageAsJson(PlacementBridge.CreateChangedEvent(_core.Placement));

    private object? SetSize(JsonElement? payload)
    {
        if (payload is not { } size)
        {
            throw new ArgumentException("island.setSize requires { width, height }.");
        }

        _pillWidth = Math.Clamp(size.GetProperty("width").GetDouble(), 24, 900); // the circle and disc pills are 38 wide
        _pillHeight = Math.Clamp(size.GetProperty("height").GetDouble(), 4, 700);

        // The window only ever grows. Resizing a transparent window while the page animates makes the
        // pill flicker, and the area around a compact pill is click-through anyway.
        if (_pillWidth > _windowWidth || _pillHeight > _windowHeight)
        {
            _windowWidth = Math.Max(_windowWidth, _pillWidth);
            _windowHeight = Math.Max(_windowHeight, _pillHeight);
            SizeWindow();
        }

        ApplyPlacement();
        ApplyExtendedStyle();
        return null;
    }

    /// <summary>The page asks for real clicks while expanded and click-through otherwise.</summary>
    private object? SetInteractive(JsonElement? payload)
    {
        if (payload is not { } json || !json.TryGetProperty("interactive", out var flag)
            || flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw new ArgumentException("island.setInteractive requires { interactive: boolean }.");
        }

        SetClickThrough(!flag.GetBoolean());
        return null;
    }

    private async Task InitializeWebViewAsync()
    {
        var userData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Peninsula", "WebView2");
        var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: userData);
        await WebView.EnsureCoreWebView2Async(environment);

        WebView.DefaultBackgroundColor = System.Drawing.Color.Transparent;
        WebView.ZoomFactor = Zoom; // the saved size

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

    private void OnFullscreenChanged(object? sender, bool active) => Dispatcher.InvokeAsync(PostFullscreen);

    /// <summary>Only a fullscreen app on the island's own screen makes it tuck away.</summary>
    private void PostFullscreen()
    {
        var active = PlacementCalculator.IsCoveredByFullscreen(
            _fullscreen.IsFullscreenAppActive, _fullscreen.FullscreenMonitorId, _core.Placement.Monitor?.Id);
        PostEvent("host.fullscreenChanged", new { active });
    }
}
