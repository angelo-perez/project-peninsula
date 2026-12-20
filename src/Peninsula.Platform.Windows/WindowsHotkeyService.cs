using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Peninsula.Core.Input;
using Peninsula.Core.Platform;

namespace Peninsula.Platform.Windows;

/// <summary>
/// Registers system-wide shortcuts with <c>RegisterHotKey</c>. Windows delivers a hotkey to the thread that registered it, so
/// one dedicated thread with its own message loop owns every registration (no window needed, so it works the same under WPF
/// or anything else). Register and unregister requests from other threads are queued to it and the caller waits for the answer.
/// </summary>
/// <remarks>
/// <see cref="Pressed"/> is raised from the thread pool, never from the hotkey thread: a listener that takes a lock the caller of
/// <see cref="TryRegister"/> holds would otherwise deadlock with that caller, which is waiting for this thread.
/// </remarks>
public sealed partial class WindowsHotkeyService : IHotkeyService
{
    private const uint ModNoRepeat = 0x4000;
    private const uint MessageHotkey = 0x0312;
    private const uint MessageQuit = 0x0012;
    private const uint MessageWork = 0x8000; // WM_APP

    private static readonly TimeSpan WorkTimeout = TimeSpan.FromSeconds(5);

    private readonly ConcurrentQueue<Action> _work = new();
    private readonly Thread _thread;
    private readonly uint _threadId;
    private bool _disposed;

    // Only touched on the hotkey thread. Native ids are unique per registration so a new combination can be registered
    // before the old one of the same shortcut is released (RegisterHotKey refuses a repeated id).
    private readonly Dictionary<int, Registration> _byCaller = [];
    private readonly Dictionary<int, int> _callerOfNative = [];
    private int _nextNativeId;

    public WindowsHotkeyService()
    {
        using var ready = new ManualResetEventSlim();
        uint threadId = 0;
        _thread = new Thread(() =>
        {
            threadId = GetCurrentThreadId();

            // Touching the queue creates it, so a request posted right after startup is not lost.
            PeekMessageW(out _, 0, 0, 0, 0);
            ready.Set();
            RunMessageLoop();
        })
        {
            IsBackground = true,
            Name = "Peninsula hotkeys",
        };
        _thread.Start();
        ready.Wait();
        _threadId = threadId;
    }

    public event EventHandler<int>? Pressed;

    public bool TryRegister(int id, HotkeyBinding binding)
    {
        if (!TryGetVirtualKey(binding.Key, out var virtualKey))
        {
            return false;
        }

        return Run(() =>
        {
            if (_byCaller.TryGetValue(id, out var existing) && existing.Binding == binding)
            {
                return true;
            }

            var nativeId = ++_nextNativeId;
            if (!RegisterHotKey(0, nativeId, (uint)binding.Modifiers | ModNoRepeat, virtualKey))
            {
                return false; // the previous registration of this id, if any, stays
            }

            if (existing is not null)
            {
                UnregisterHotKey(0, existing.NativeId);
                _callerOfNative.Remove(existing.NativeId);
            }

            _byCaller[id] = new Registration(nativeId, binding);
            _callerOfNative[nativeId] = id;
            return true;
        });
    }

    public void Unregister(int id)
    {
        Run(() =>
        {
            if (_byCaller.Remove(id, out var existing))
            {
                UnregisterHotKey(0, existing.NativeId);
                _callerOfNative.Remove(existing.NativeId);
            }

            return true;
        });
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        PostThreadMessageW(_threadId, MessageQuit, 0, 0);
        _thread.Join(TimeSpan.FromSeconds(2));
    }

    /// <summary>Runs <paramref name="action"/> on the hotkey thread and returns its answer (false if the thread is gone or stuck).</summary>
    private bool Run(Func<bool> action)
    {
        if (_disposed || !_thread.IsAlive)
        {
            return false;
        }

        using var done = new ManualResetEventSlim();
        var result = false;
        _work.Enqueue(() =>
        {
            try
            {
                result = action();
            }
            finally
            {
                done.Set();
            }
        });

        return PostThreadMessageW(_threadId, MessageWork, 0, 0) && done.Wait(WorkTimeout) && result;
    }

    private void RunMessageLoop()
    {
        while (GetMessageW(out var message, 0, 0, 0) > 0)
        {
            if (message.Message == MessageHotkey)
            {
                if (_callerOfNative.TryGetValue((int)message.WParam, out var caller))
                {
                    ThreadPool.QueueUserWorkItem(_ => Pressed?.Invoke(this, caller));
                }
            }
            else if (message.Message == MessageWork)
            {
                while (_work.TryDequeue(out var work))
                {
                    work();
                }
            }
        }

        foreach (var registration in _byCaller.Values)
        {
            UnregisterHotKey(0, registration.NativeId);
        }

        _byCaller.Clear();
        _callerOfNative.Clear();

        // Anyone still waiting gets a "no" instead of a timeout.
        while (_work.TryDequeue(out var work))
        {
            work();
        }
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

    private sealed record Registration(int NativeId, HotkeyBinding Binding);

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
