using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Peninsula.Core.Input;
using Peninsula.Core.Placement;
using Peninsula.Core.Platform;

namespace Peninsula.App;

/// <summary>
/// The outlines of the six slots, shown while the island is dragged; the one it would lock to is lit and slightly bigger.
/// Six small click-through windows rather than one the size of the screen, which would cost more and could look like a
/// fullscreen app. They are made on the first drag and reused. Use from the UI thread only.
/// </summary>
internal sealed class SlotOverlay
{
    private const double Room = 8;    // empty space around an outline, inside its window, for the lit one to grow into (DIPs)
    private const double Growth = 4;  // how far the lit outline grows on each side (DIPs)

    private static readonly Duration Fade = TimeSpan.FromMilliseconds(140);

    private static readonly IslandPlacement[] Slots =
        [.. IslandPlacement.Edges.SelectMany(edge =>
            IslandPlacement.Alignments.Select(align => new IslandPlacement { Edge = edge, Align = align }))];

    private Outline[]? _outlines;
    private (string Monitor, double Width, double Height) _laidOutFor;
    private int _lit = -1;
    private bool _shown;

    /// <summary>
    /// Shows the outlines on the screen under <paramref name="pointer"/>, the size of the island (DIPs), with the slot a drop
    /// there would pick lit. Call it for every move of a drag: only what changed is redrawn.
    /// </summary>
    /// <returns>True when the windows were not showing before, so the caller can raise the island above them.</returns>
    public bool Show(IReadOnlyList<MonitorInfo> monitors, ScreenPoint pointer, double width, double height)
    {
        // The same call the drop makes, so what is lit is where the island lands.
        if (PlacementCalculator.Nearest(monitors, pointer) is not { } target
            || PlacementCalculator.Resolve(monitors, target.Monitor) is not { } monitor)
        {
            return false;
        }

        _outlines ??= [.. Slots.Select(_ => new Outline())];
        var appearing = !_shown;
        var layout = (monitor.Id, width, height);
        if (appearing || layout != _laidOutFor)
        {
            _laidOutFor = layout;
            _lit = -1;
            for (var i = 0; i < Slots.Length; i++)
            {
                _outlines[i].Place(monitor, width, height, Slots[i]);
            }
        }

        var lit = Array.FindIndex(Slots, slot => slot.Edge == target.Edge && slot.Align == target.Align);
        if (lit != _lit)
        {
            _lit = lit;
            for (var i = 0; i < Slots.Length; i++)
            {
                _outlines[i].SetLit(i == lit);
            }
        }

        if (appearing)
        {
            _shown = true;
            foreach (var outline in _outlines)
            {
                outline.Appear();
            }
        }

        return appearing;
    }

    public void Hide()
    {
        if (!_shown || _outlines is null)
        {
            return;
        }

        _shown = false;
        foreach (var outline in _outlines)
        {
            outline.Disappear();
        }
    }

    public void Close()
    {
        foreach (var outline in _outlines ?? [])
        {
            outline.Close();
        }

        _outlines = null;
        _shown = false;
    }

    /// <summary>Windows' "show animations" setting; without it everything changes at once.</summary>
    private static bool Animated => SystemParameters.ClientAreaAnimation;

    private sealed class Outline : Window
    {
        private static readonly Brush Glass = Frozen(Color.FromArgb(0x80, 0x10, 0x10, 0x16));
        private static readonly Brush LitGlass = Frozen(Color.FromArgb(0xC0, 0x3A, 0x3A, 0x46));
        private static readonly Brush Edge = Frozen(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF));
        private static readonly Brush LitEdge = Frozen(Color.FromArgb(0xF0, 0xFF, 0xFF, 0xFF));
        private static readonly DoubleCollection Dashes = FrozenDashes();

        private readonly Rectangle _shape = new() { Margin = new Thickness(Room) };
        private int _fades; // tells a finished fade-out whether the outline was asked back in the meantime
        private double _height; // the island's height (DIPs), for the corner radius

        public Outline()
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowActivated = false;
            ShowInTaskbar = false;
            Focusable = false;
            IsHitTestVisible = false;
            Content = _shape;
            SetLit(false);

            SourceInitialized += (_, _) => ApplyStyle();
            ContentRendered += (_, _) => ApplyStyle(); // WPF rewrites window styles while it finishes showing
            new WindowInteropHelper(this).EnsureHandle();
        }

        /// <summary>Puts the window where the island would sit in <paramref name="slot"/>, plus the room around it.</summary>
        public void Place(MonitorInfo monitor, double width, double height, IslandPlacement slot)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var (x, y) = PlacementCalculator.WindowOrigin(
                monitor, (int)Math.Round(width * monitor.Scale), (int)Math.Round(height * monitor.Scale), slot);
            var room = (int)Math.Round(Room * monitor.Scale);

            // Onto the screen first (its middle is safely inside), so that WPF knows the scale before it sizes the window.
            NativeMethods.MoveWindow(
                hwnd, (monitor.WorkArea.Left + monitor.WorkArea.Right) / 2, (monitor.WorkArea.Top + monitor.WorkArea.Bottom) / 2);
            Width = width + (2 * Room);
            Height = height + (2 * Room);
            _height = height;
            NativeMethods.MoveWindow(hwnd, x - room, y - room);
        }

        public void SetLit(bool lit)
        {
            _shape.Fill = lit ? LitGlass : Glass;
            _shape.Stroke = lit ? LitEdge : Edge;
            _shape.StrokeThickness = lit ? 2 : 1;
            _shape.StrokeDashArray = lit ? null : Dashes;
            // Rounded like the pill: half the height, up to 24.
            _shape.RadiusX = _shape.RadiusY = Math.Min((_height + (lit ? 2 * Growth : 0)) / 2, 24);

            var margin = new Thickness(lit ? Room - Growth : Room);
            if (Animated)
            {
                _shape.BeginAnimation(MarginProperty, new ThicknessAnimation(margin, Fade) { EasingFunction = new CubicEase() });
            }
            else
            {
                _shape.BeginAnimation(MarginProperty, null);
                _shape.Margin = margin;
            }
        }

        public void Appear()
        {
            _fades++;
            BeginAnimation(OpacityProperty, null);
            Opacity = Animated ? 0 : 1;
            Show();
            ApplyStyle();
            if (Animated)
            {
                BeginAnimation(OpacityProperty, new DoubleAnimation(1, Fade));
            }
        }

        public void Disappear()
        {
            var fade = ++_fades;
            if (!Animated)
            {
                Hide();
                return;
            }

            var animation = new DoubleAnimation(0, Fade);
            animation.Completed += (_, _) =>
            {
                if (fade == _fades)
                {
                    Hide();
                }
            };
            BeginAnimation(OpacityProperty, animation);
        }

        private void ApplyStyle() => NativeMethods.ApplyOverlayStyle(new WindowInteropHelper(this).Handle, clickThrough: true);

        private static SolidColorBrush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static DoubleCollection FrozenDashes()
        {
            var dashes = new DoubleCollection { 4, 4 };
            dashes.Freeze();
            return dashes;
        }
    }
}
