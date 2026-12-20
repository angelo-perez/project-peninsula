using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Peninsula.Core.Platform;

namespace Peninsula.Platform.Windows;

/// <summary>
/// Watches the clipboard for text with <c>AddClipboardFormatListener</c>. All of it happens on one small thread that
/// owns a message-only window and its own message loop (the same approach as <see cref="WindowsHotkeyService"/>), so it
/// needs no WPF window and costs nothing while <see cref="StartWatching"/> has not been called.
/// <para>
/// Not recorded: anything this source wrote itself (it adds a private marker format to its own writes), and anything
/// the copying app marked as sensitive, the way password managers do with
/// <c>ExcludeClipboardContentFromMonitorProcessing</c>, <c>CanIncludeInClipboardHistory</c> and
/// <c>CanUploadToCloudClipboard</c> (the last two set to 0).
/// </para>
/// </summary>
public sealed partial class WindowsClipboardSource : IClipboardSource
{
    private const uint CfUnicodeText = 13;
    private const uint MessageClipboardUpdate = 0x031D;
    private const uint MessageApp = 0x8000;
    private const uint MessageQuit = 0x0012;
    private const uint GmemMoveable = 0x0002;
    private const ushort VkControl = 0x11;
    private const ushort VkV = 0x56;
    private const uint KeyEventKeyUp = 0x0002;
    private const uint InputKeyboard = 1;
    private const int ReadAttempts = 6;
    private const int ReadRetryMilliseconds = 25;

    /// <summary>Anything larger than this (in bytes) is not worth reading: the history ignores it anyway.</summary>
    private const int MaxTextBytes = 20_000 * 2 + 16;

    private static readonly nint MessageOnlyParent = -3;

    private readonly object _gate = new();
    private readonly ConcurrentQueue<(Action Action, ManualResetEventSlim Done)> _work = new();
    private Thread? _thread;
    private uint _threadId;
    private nint _window;

    private uint _markerFormat;
    private uint _excludeFormat;
    private uint _canIncludeInHistoryFormat;
    private uint _canUploadFormat;

    public bool IsSupported => true;

    /// <summary>Raised on the clipboard thread.</summary>
    public event EventHandler<string>? TextCopied;

    public void StartWatching()
    {
        lock (_gate)
        {
            if (_thread is not null)
            {
                return;
            }

            using var ready = new ManualResetEventSlim();
            var started = false;
            uint threadId = 0;

            var thread = new Thread(() =>
            {
                threadId = GetCurrentThreadId();
                var window = CreateWindowExW(0, "STATIC", null, 0, 0, 0, 0, 0, MessageOnlyParent, 0, 0, 0);
                if (window != 0 && AddClipboardFormatListener(window))
                {
                    _window = window;
                    _markerFormat = RegisterClipboardFormatW("Peninsula.Internal");
                    _excludeFormat = RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing");
                    _canIncludeInHistoryFormat = RegisterClipboardFormatW("CanIncludeInClipboardHistory");
                    _canUploadFormat = RegisterClipboardFormatW("CanUploadToCloudClipboard");
                    started = true;
                }

                // Touching the queue creates it, so a quit request posted right after startup is not lost.
                PeekMessageW(out _, 0, 0, 0, 0);
                ready.Set();
                if (!started)
                {
                    if (window != 0)
                    {
                        DestroyWindow(window);
                    }

                    return;
                }

                RunLoop(window);
                RemoveClipboardFormatListener(window);
                DestroyWindow(window);
                _window = 0;
            })
            {
                IsBackground = true,
                Name = "Peninsula clipboard",
            };

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.Wait();

            if (!started)
            {
                thread.Join();
                return;
            }

            _thread = thread;
            _threadId = threadId;
        }
    }

    public void StopWatching()
    {
        lock (_gate)
        {
            if (_thread is null)
            {
                return;
            }

            PostThreadMessageW(_threadId, MessageQuit, 0, 0);
            _thread.Join(TimeSpan.FromSeconds(2));
            _thread = null;
        }
    }

    public void SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Run(() => WriteText(text));
    }

    public void SendPaste()
    {
        // Ctrl down, V down, V up, Ctrl up: what a person pressing Ctrl+V sends.
        Span<Input> inputs =
        [
            Key(VkControl, 0),
            Key(VkV, 0),
            Key(VkV, KeyEventKeyUp),
            Key(VkControl, KeyEventKeyUp),
        ];
        unsafe
        {
            fixed (Input* pointer = inputs)
            {
                // Windows refuses (returns 0) when the target runs elevated; there is nothing more to try then.
                _ = SendInput((uint)inputs.Length, pointer, sizeof(Input));
            }
        }
    }

    public void Dispose() => StopWatching();

    private static Input Key(ushort virtualKey, uint flags) => new()
    {
        Type = InputKeyboard,
        Union = new InputUnion { Keyboard = new KeyboardInput { VirtualKey = virtualKey, Flags = flags } },
    };

    private void RunLoop(nint window)
    {
        while (GetMessageW(out var message, 0, 0, 0) > 0)
        {
            if (message.Message == MessageClipboardUpdate)
            {
                ReadClipboard(window);
            }
            else if (message.Message == MessageApp)
            {
                while (_work.TryDequeue(out var item))
                {
                    try
                    {
                        item.Action();
                    }
                    finally
                    {
                        item.Done.Set();
                    }
                }
            }
        }

        // The loop is over: release anyone still waiting for work that will never run.
        while (_work.TryDequeue(out var item))
        {
            item.Done.Set();
        }
    }

    /// <summary>Runs <paramref name="action"/> on the clipboard thread and waits for it. Does nothing when not watching.</summary>
    private void Run(Action action)
    {
        var window = _window;
        if (window == 0)
        {
            return;
        }

        using var done = new ManualResetEventSlim();
        _work.Enqueue((action, done));
        if (PostMessageW(window, MessageApp, 0, 0))
        {
            done.Wait(TimeSpan.FromSeconds(2));
        }
    }

    private void ReadClipboard(nint window)
    {
        string? text = null;
        if (!TryOpen(window))
        {
            return;
        }

        try
        {
            if (!IsClipboardFormatAvailable(CfUnicodeText) || IsMarked())
            {
                return;
            }

            var handle = GetClipboardData(CfUnicodeText);
            if (handle == 0 || GlobalSize(handle) > MaxTextBytes)
            {
                return;
            }

            var pointer = GlobalLock(handle);
            if (pointer == 0)
            {
                return;
            }

            try
            {
                text = Marshal.PtrToStringUni(pointer);
            }
            finally
            {
                GlobalUnlock(handle);
            }
        }
        finally
        {
            CloseClipboard();
        }

        if (!string.IsNullOrEmpty(text))
        {
            TextCopied?.Invoke(this, text);
        }
    }

    /// <summary>Our own write, or content the copying app asked not to have recorded. Call with the clipboard open.</summary>
    private bool IsMarked()
    {
        if (_markerFormat != 0 && IsClipboardFormatAvailable(_markerFormat))
        {
            return true;
        }

        if (_excludeFormat != 0 && IsClipboardFormatAvailable(_excludeFormat))
        {
            return true;
        }

        return IsZeroFlag(_canIncludeInHistoryFormat) || IsZeroFlag(_canUploadFormat);
    }

    private static bool IsZeroFlag(uint format)
    {
        if (format == 0 || !IsClipboardFormatAvailable(format))
        {
            return false;
        }

        var handle = GetClipboardData(format);
        if (handle == 0 || GlobalSize(handle) < sizeof(uint))
        {
            return false;
        }

        var pointer = GlobalLock(handle);
        if (pointer == 0)
        {
            return false;
        }

        try
        {
            return Marshal.ReadInt32(pointer) == 0;
        }
        finally
        {
            GlobalUnlock(handle);
        }
    }

    private void WriteText(string text)
    {
        if (!TryOpen(_window))
        {
            return;
        }

        try
        {
            EmptyClipboard();
            var content = AllocateText(text);
            if (content != 0 && SetClipboardData(CfUnicodeText, content) == 0)
            {
                GlobalFree(content);
            }

            // The marker tells our own listener that this change is ours.
            var marker = GlobalAlloc(GmemMoveable, 1);
            if (marker != 0 && SetClipboardData(_markerFormat, marker) == 0)
            {
                GlobalFree(marker);
            }
        }
        finally
        {
            CloseClipboard();
        }
    }

    private static nint AllocateText(string text)
    {
        var bytes = (nuint)((text.Length + 1) * sizeof(char));
        var handle = GlobalAlloc(GmemMoveable, bytes);
        if (handle == 0)
        {
            return 0;
        }

        var pointer = GlobalLock(handle);
        if (pointer == 0)
        {
            GlobalFree(handle);
            return 0;
        }

        Marshal.Copy(text.ToCharArray(), 0, pointer, text.Length);
        Marshal.WriteInt16(pointer, text.Length * sizeof(char), 0); // the terminating zero
        GlobalUnlock(handle);
        return handle;
    }

    /// <summary>The copying app can hold the clipboard for a moment, so try a few times.</summary>
    private static bool TryOpen(nint window)
    {
        for (var attempt = 0; attempt < ReadAttempts; attempt++)
        {
            if (OpenClipboard(window))
            {
                return true;
            }

            Thread.Sleep(ReadRetryMilliseconds);
        }

        return false;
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

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X;
        public int Y;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public nuint ExtraInfo;
    }

    // The union is as large as its biggest member (the mouse one); SendInput checks the total size.
    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)]
        public MouseInput Mouse;

        [FieldOffset(0)]
        public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputUnion Union;
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowExW(
        uint exStyle, string className, string? windowName, uint style, int x, int y, int width, int height,
        nint parent, nint menu, nint instance, nint parameter);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AddClipboardFormatListener(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RemoveClipboardFormatListener(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EmptyClipboard();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsClipboardFormatAvailable(uint format);

    [LibraryImport("user32.dll")]
    private static partial nint GetClipboardData(uint format);

    [LibraryImport("user32.dll")]
    private static partial nint SetClipboardData(uint format, nint memory);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormatW(string name);

    [LibraryImport("user32.dll")]
    private static partial int GetMessageW(out NativeMessage message, nint window, uint filterMin, uint filterMax);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessageW(out NativeMessage message, nint window, uint filterMin, uint filterMax, uint removeFlags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(nint window, uint message, nuint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostThreadMessageW(uint threadId, uint message, nuint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    private static unsafe partial uint SendInput(uint count, Input* inputs, int size);

    [LibraryImport("kernel32.dll")]
    private static partial nint GlobalAlloc(uint flags, nuint bytes);

    [LibraryImport("kernel32.dll")]
    private static partial nint GlobalFree(nint memory);

    [LibraryImport("kernel32.dll")]
    private static partial nint GlobalLock(nint memory);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint memory);

    [LibraryImport("kernel32.dll")]
    private static partial nuint GlobalSize(nint memory);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();
}
