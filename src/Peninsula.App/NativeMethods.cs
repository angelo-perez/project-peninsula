using System.Runtime.InteropServices;

namespace Peninsula.App;

internal static partial class NativeMethods
{
    public const int GwlExStyle = -20;
    public const nint WsExTransparent = 0x00000020;  // click-through: mouse input falls to the window behind
    public const nint WsExToolWindow = 0x00000080;   // keep out of Alt+Tab and the taskbar
    public const nint WsExNoActivate = 0x08000000;   // clicking the island must not steal focus

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    public static partial nint GetWindowLongPtr(nint hWnd, int nIndex);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    public static partial nint SetWindowLongPtr(nint hWnd, int nIndex, nint newLong);

    [StructLayout(LayoutKind.Sequential)]
    public struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowRect(nint hWnd, out NativeRect rect);

    public const int WmSettingChange = 0x001A;
    public const int WmDisplayChange = 0x007E;
    public const nint SpiSetWorkArea = 0x002F;       // the taskbar moved, resized or was set to hide
    public const uint SwpNoSize = 0x0001;
    public const uint SwpNoZOrder = 0x0004;
    public const uint SwpNoActivate = 0x0010;

    public const uint SwpNoMove = 0x0002;
    public const nint HwndTopmost = -1;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(nint hWnd, nint insertAfter, int x, int y, int cx, int cy, uint flags);

    /// <summary>
    /// Sets the tool-window and no-activate styles, and click-through as asked. Idempotent and cheap, so it is safe to call
    /// whenever something might have reset the style.
    /// </summary>
    public static void ApplyOverlayStyle(nint hwnd, bool clickThrough)
    {
        if (hwnd == 0)
        {
            return;
        }

        var current = GetWindowLongPtr(hwnd, GwlExStyle);
        var wanted = current | WsExToolWindow | WsExNoActivate;
        wanted = clickThrough ? wanted | WsExTransparent : wanted & ~WsExTransparent;
        if (wanted != current)
        {
            SetWindowLongPtr(hwnd, GwlExStyle, wanted);
        }
    }

    /// <summary>Moves a window without resizing it, raising it or giving it focus. Physical pixels.</summary>
    public static void MoveWindow(nint hwnd, int x, int y) =>
        SetWindowPos(hwnd, 0, x, y, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);

    /// <summary>Puts a window back above the other always-on-top windows.</summary>
    public static void RaiseTopmost(nint hwnd) =>
        SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
}
