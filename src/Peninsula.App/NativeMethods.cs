using System.Runtime.InteropServices;

namespace Peninsula.App;

internal static partial class NativeMethods
{
    public const int GwlExStyle = -20;
    public const nint WsExToolWindow = 0x00000080;   // keep out of Alt+Tab and the taskbar
    public const nint WsExNoActivate = 0x08000000;   // clicking the island must not steal focus

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    public static partial nint GetWindowLongPtr(nint hWnd, int nIndex);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    public static partial nint SetWindowLongPtr(nint hWnd, int nIndex, nint newLong);
}
