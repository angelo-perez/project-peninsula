using System.Runtime.InteropServices;
using Peninsula.Core.Input;
using Peninsula.Core.Platform;

namespace Peninsula.Platform.Windows;

/// <summary>
/// Registers one system-wide shortcut with <c>RegisterHotKey</c>. It runs a tiny dedicated thread with
/// its own message loop (hotkeys are delivered to the registering thread), so it needs no window and
/// works the same under WPF or anything else. <see cref="Pressed"/> is raised on that thread.
/// </summary>
public sealed partial class WindowsHotkeyService : IHotkeyService
{
    private const int HotkeyId = 1;
    private const uint ModNoRepeat = 0x4000;
    private const uint MessageHotkey = 0x0312;
    private const uint MessageQuit = 0x0012;

    private readonly object _gate = new();
    private Thread? _thread;
    private uint _threadId;

    public event EventHandler? Pressed;

    public bool TryRegister(HotkeyBinding binding)
    {
        if (!TryGetVirtualKey(binding.Key, out var virtualKey))
        {
            return false;
        }

        lock (_gate)
        {
            Stop();

            using var ready = new ManualResetEventSlim();
            var registered = false;
            uint threadId = 0;

            var thread = new Thread(() =>
            {
                threadId = GetCurrentThreadId();
                registered = RegisterHotKey(0, HotkeyId, (uint)binding.Modifiers | ModNoRepeat, virtualKey);

                // Touching the queue creates it, so a quit request posted right after startup is not lost.
                PeekMessageW(out _, 0, 0, 0, 0);
                ready.Set();
                if (!registered)
                {
                    return;
                }

                while (GetMessageW(out var message, 0, 0, 0) > 0)
                {
                    if (message.Message == MessageHotkey)
                    {
                        Pressed?.Invoke(this, EventArgs.Empty);
                    }
                }

                UnregisterHotKey(0, HotkeyId);
            })
            {
                IsBackground = true,
                Name = "Peninsula hotkey",
            };

            thread.Start();
            ready.Wait();

            if (!registered)
            {
                thread.Join();
                return false;
            }

            _thread = thread;
            _threadId = threadId;
            return true;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            Stop();
        }
    }

    private void Stop()
    {
        if (_thread is null)
        {
            return;
        }

        PostThreadMessageW(_threadId, MessageQuit, 0, 0);
        _thread.Join(TimeSpan.FromSeconds(2));
        _thread = null;
    }

    private static bool TryGetVirtualKey(string key, out uint virtualKey)
    {
        virtualKey = 0;
        if (key.Length == 1 && (key[0] is >= 'A' and <= 'Z' or >= '0' and <= '9'))
        {
            virtualKey = key[0]; // VK codes for letters and digits equal their ASCII codes.
        }
        else if (key == "Space")
        {
            virtualKey = 0x20;
        }
        else if (key.Length is 2 or 3 && key[0] == 'F' && int.TryParse(key.AsSpan(1), out var number) && number is >= 1 and <= 24)
        {
            virtualKey = (uint)(0x70 + number - 1);
        }

        return virtualKey != 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMessage
    {
        public nint Window;
        public uint Message;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int X;
        public int Y;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint virtualKey);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint window, int id);

    [LibraryImport("user32.dll")]
    private static partial int GetMessageW(out NativeMessage message, nint window, uint filterMin, uint filterMax);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessageW(out NativeMessage message, nint window, uint filterMin, uint filterMax, uint removeFlags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostThreadMessageW(uint threadId, uint message, nuint wParam, nint lParam);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();
}
