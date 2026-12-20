using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Peninsula.Core.Input;
using Peninsula.Core.Platform;

namespace Peninsula.Platform.Windows;

/// <summary>
/// Records a shortcut by listening to the keyboard with a low-level hook (<c>WH_KEYBOARD_LL</c>). The hook exists only while a
/// recording runs, which a click starts and which ends on the first complete combination, Escape, <see cref="Cancel"/> or after
/// <see cref="Timeout"/>. It keeps nothing but the final combination, and swallows the keys it sees so they neither type into
/// an app nor trigger a registered hotkey. The island itself never takes focus, which is why a hook is used.
/// </summary>
public sealed partial class WindowsShortcutRecorder : IShortcutRecorder, IDisposable
{
    /// <summary>How long a recording waits for a combination.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);

    // After the combination is complete the hook stays until its keys are released (or this long), so no app sees a key-up
    // for a key whose key-down was swallowed.
    private static readonly TimeSpan ReleaseGrace = TimeSpan.FromMilliseconds(1500);

    private const int WhKeyboardLl = 13;
    private const uint MessageKeyDown = 0x0100;
    private const uint MessageKeyUp = 0x0101;
    private const uint MessageSysKeyDown = 0x0104;
    private const uint MessageSysKeyUp = 0x0105;
    private const uint MessageQuit = 0x0012;
    private const uint InjectedFlag = 0x10; // LLKHF_INJECTED

    // The hook callback is a static function pointer, so it reaches the running session through this field.
    private static volatile Session? s_active;

    private readonly object _gate = new();
    private Session? _session;

    public bool IsSupported => true;

    public async Task<HotkeyBinding?> RecordAsync(CancellationToken cancellationToken = default)
    {
        Session session;
        lock (_gate)
        {
            if (_session is { Finished: false })
            {
                return null; // one recording at a time
            }

            _session?.Abort(); // the previous one is only waiting for keys to be released
            session = _session = new Session();
        }

        if (!session.Start())
        {
            return null;
        }

        using var registration = cancellationToken.Register(session.Cancel);
        return await session.Result.Task.ConfigureAwait(false);
    }

    public void Cancel()
    {
        Session? session;
        lock (_gate)
        {
            session = _session;
        }

        session?.Cancel();
    }

    /// <summary>Ends a running recording at once and lets go of the keyboard.</summary>
    public void Dispose()
    {
        Session? session;
        lock (_gate)
        {
            session = _session;
            _session = null;
        }

        session?.Abort();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe nint HookProc(int code, nint wParam, nint lParam)
    {
        try
        {
            if (code >= 0 && s_active is { } session)
            {
                var data = (KeyboardHookData*)lParam;
                if ((data->Flags & InjectedFlag) == 0)
                {
                    var message = (uint)wParam;
                    var down = message is MessageKeyDown or MessageSysKeyDown;
                    if ((down || message is MessageKeyUp or MessageSysKeyUp) && session.OnKey(data->VirtualKey, down))
                    {
                        return 1;
                    }
                }
            }
        }
#pragma warning disable CA1031 // An exception must never cross the native boundary.
        catch (Exception)
#pragma warning restore CA1031
        {
            // Fall through: when in doubt, let the key reach its target.
        }

        return CallNextHookEx(0, code, wParam, lParam);
    }

    private sealed class Session : IDisposable
    {
        private readonly ShortcutKeyTracker _tracker = new();
        private readonly object _lock = new();
        private Thread? _thread;
        private uint _threadId;
        private Timer? _timeout;
        private Timer? _grace;
        private bool _quitPosted;

        public TaskCompletionSource<HotkeyBinding?> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>True once the result is known (the hook may still wait for keys to be released).</summary>
        public bool Finished => Result.Task.IsCompleted;

        public unsafe bool Start()
        {
            using var ready = new ManualResetEventSlim();
            var installed = false;
            _thread = new Thread(() =>
            {
                _threadId = GetCurrentThreadId();
                PeekMessageW(out _, 0, 0, 0, 0); // creates the queue so a quit posted early is not lost
                s_active = this;
                var hook = SetWindowsHookExW(WhKeyboardLl, &HookProc, GetModuleHandleW(null), 0);
                installed = hook != 0;
                ready.Set();

                if (installed)
                {
                    while (GetMessageW(out _, 0, 0, 0) > 0)
                    {
                    }

                    UnhookWindowsHookEx(hook);
                }

                if (ReferenceEquals(s_active, this))
                {
                    s_active = null;
                }

                Result.TrySetResult(null);
                Dispose();
            })
            {
                IsBackground = true,
                Name = "Peninsula shortcut recorder",
            };
            _thread.Start();
            ready.Wait();

            if (!installed)
            {
                _thread.Join();
                return false;
            }

            _timeout = new Timer(_ => Finish(null), null, Timeout, System.Threading.Timeout.InfiniteTimeSpan);
            return true;
        }

        /// <summary>Called by the hook for every key event; true means swallow it.</summary>
        public bool OnKey(uint virtualKey, bool down)
        {
            var disposition = _tracker.OnKey(virtualKey, down, out var result);
            switch (disposition)
            {
                case KeyDisposition.Completed:
                    Finish(result);
                    return true;
                case KeyDisposition.Cancelled:
                    Finish(null);
                    return true;
                case KeyDisposition.Swallow:
                    if (Finished && _tracker.HeldCount == 0)
                    {
                        PostQuit();
                    }

                    return true;
                default:
                    return false;
            }
        }

        public void Cancel() => Finish(null);

        public void Dispose()
        {
            _timeout?.Dispose();
            lock (_lock)
            {
                _grace?.Dispose();
            }
        }

        /// <summary>Ends the recording at once, whether or not keys are still held.</summary>
        public void Abort()
        {
            Finish(null);
            PostQuit();
            _thread?.Join(TimeSpan.FromSeconds(1));
        }

        private void Finish(HotkeyBinding? binding)
        {
            if (!Result.TrySetResult(binding))
            {
                return;
            }

            _timeout?.Dispose();
            if (_tracker.HeldCount == 0)
            {
                PostQuit();
                return;
            }

            // Wait for the held keys to come up, but never keep the keyboard for long.
            lock (_lock)
            {
                _grace = new Timer(_ => PostQuit(), null, ReleaseGrace, System.Threading.Timeout.InfiniteTimeSpan);
            }
        }

        private void PostQuit()
        {
            lock (_lock)
            {
                if (_quitPosted || _threadId == 0)
                {
                    return;
                }

                _quitPosted = true;
                PostThreadMessageW(_threadId, MessageQuit, 0, 0);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardHookData
    {
        public uint VirtualKey;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public nuint ExtraInfo;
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

    [LibraryImport("user32.dll", SetLastError = true)]
    private static unsafe partial nint SetWindowsHookExW(
        int idHook, delegate* unmanaged[Stdcall]<int, nint, nint, nint> callback, nint module, uint threadId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnhookWindowsHookEx(nint hook);

    [LibraryImport("user32.dll")]
    private static partial nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);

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

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandleW(string? moduleName);
}
