using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Peninsula.Core.Input;
using Peninsula.Core.Platform;

namespace Peninsula.Platform.Windows;

/// <summary>
/// A global low-level mouse hook (<c>WH_MOUSE_LL</c>) feeding <see cref="IslandPointerFilter"/>. The island
/// window is click-through, so this is the only way it can hear a middle click. Only button presses are
/// handled; mouse moves are read only while the middle button is held on the island, so the idle cost is effectively zero.
/// <para>Install and dispose on a thread that pumps messages, for example the WPF UI thread. Windows drops
/// a hook that stays slow for about 300 ms, so event handlers must return quickly.</para>
/// </summary>
public sealed unsafe partial class WindowsMouseHook(Func<ScreenRect> islandBounds) : IPointerGestureSource
{
    private const int WhMouseLl = 14;
    private const uint MessageMove = 0x0200;
    private const uint MessageLeftDown = 0x0201;
    private const uint MessageRightDown = 0x0204;
    private const uint MessageMiddleDown = 0x0207;
    private const uint MessageMiddleUp = 0x0208;
    private const uint MessageXButtonDown = 0x020B;
    private const uint InjectedFlag = 0x01; // LLMHF_INJECTED: synthetic input from other tools stays untouched.
    private const int MetricDragWidth = 68;  // SM_CXDRAG
    private const int MetricDragHeight = 69; // SM_CYDRAG

    // The hook callback is a static function pointer, so it reaches its owner through this field.
    private static WindowsMouseHook? s_active;

    private readonly IslandPointerFilter _filter = new();
    private nint _hook;

    public bool IsInteractive
    {
        get => _filter.IsInteractive;
        set => _filter.IsInteractive = value;
    }

    public event EventHandler? ToggleRequested
    {
        add => _filter.ToggleRequested += value;
        remove => _filter.ToggleRequested -= value;
    }

    public event EventHandler? DismissRequested
    {
        add => _filter.DismissRequested += value;
        remove => _filter.DismissRequested -= value;
    }

    public event EventHandler<ScreenPoint>? DragStarted
    {
        add => _filter.DragStarted += value;
        remove => _filter.DragStarted -= value;
    }

    public event EventHandler<ScreenPoint>? DragMoved
    {
        add => _filter.DragMoved += value;
        remove => _filter.DragMoved -= value;
    }

    public event EventHandler<ScreenPoint>? DragEnded
    {
        add => _filter.DragEnded += value;
        remove => _filter.DragEnded -= value;
    }

    public void Start()
    {
        if (_hook != 0)
        {
            return;
        }

        _filter.DragWidth = GetSystemMetrics(MetricDragWidth);
        _filter.DragHeight = GetSystemMetrics(MetricDragHeight);
        s_active = this;
        _hook = SetWindowsHookExW(WhMouseLl, &HookProc, GetModuleHandleW(null), 0);
        if (_hook == 0)
        {
            s_active = null;
            throw new InvalidOperationException(
                $"Could not install the mouse hook (Win32 error {Marshal.GetLastPInvokeError()}).");
        }
    }

    public void Dispose()
    {
        if (_hook != 0)
        {
            UnhookWindowsHookEx(_hook);
            _hook = 0;
        }

        if (ReferenceEquals(s_active, this))
        {
            s_active = null;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint HookProc(int code, nint wParam, nint lParam)
    {
        try
        {
            if (code >= 0 && s_active is { } self && self.ShouldSwallow((uint)wParam, (MouseHookData*)lParam))
            {
                return 1;
            }
        }
#pragma warning disable CA1031 // An exception must never cross the native boundary.
        catch (Exception)
#pragma warning restore CA1031
        {
            // Fall through: when in doubt, let the click reach its target.
        }

        return CallNextHookEx(0, code, wParam, lParam);
    }

    private bool ShouldSwallow(uint message, MouseHookData* data)
    {
        if (message == MessageMove)
        {
            if (_filter.IsTracking)
            {
                _filter.OnMove(data->X, data->Y);
            }

            return false; // the pointer must keep moving
        }

        if (message == MessageMiddleUp)
        {
            return _filter.OnButtonUp(PointerButton.Middle, data->X, data->Y);
        }

        PointerButton? button = message switch
        {
            MessageLeftDown => PointerButton.Left,
            MessageRightDown => PointerButton.Right,
            MessageMiddleDown => PointerButton.Middle,
            MessageXButtonDown => PointerButton.Other,
            _ => null,
        };

        if (button is null || (data->Flags & InjectedFlag) != 0)
        {
            return false;
        }

        return _filter.OnButtonDown(button.Value, data->X, data->Y, islandBounds());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseHookData
    {
        public int X;
        public int Y;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public nuint ExtraInfo;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint SetWindowsHookExW(
        int idHook, delegate* unmanaged[Stdcall]<int, nint, nint, nint> callback, nint module, uint threadId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnhookWindowsHookEx(nint hook);

    [LibraryImport("user32.dll")]
    private static partial nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandleW(string? moduleName);
}
