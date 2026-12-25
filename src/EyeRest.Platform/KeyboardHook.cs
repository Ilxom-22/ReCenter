using System.Diagnostics;
using System.Runtime.InteropServices;

namespace EyeRest.Platform;

/// <summary>Low-level keyboard block on its own thread, so a busy UI thread cannot stall it. Records nothing.</summary>
internal sealed class KeyboardHook
{
    private readonly Native.LowLevelKeyboardProc _proc;
    private readonly ManualResetEventSlim _ready = new();
    private readonly Stopwatch _since = new();
    private KeyFilter _filter = new([]);
    private IntPtr _handle;
    private uint _threadId;
    private long _expiresAt;
    private volatile bool _stopped;

    private KeyboardHook(TimeSpan lifetime)
    {
        _proc = OnKey;
        Extend(lifetime);
    }

    public bool IsInstalled => Volatile.Read(ref _handle) != IntPtr.Zero;

    public static KeyboardHook Start(TimeSpan lifetime)
    {
        var hook = new KeyboardHook(lifetime);
        new Thread(hook.Run) { IsBackground = true, Name = "Recenter keyboard block", Priority = ThreadPriority.Highest }.Start();
        hook._ready.Wait(TimeSpan.FromSeconds(2));
        return hook;
    }

    /// <summary>Second line of defence: past this point every key passes, whatever else happens.</summary>
    public void Extend(TimeSpan lifetime) =>
        Interlocked.Exchange(ref _expiresAt, Environment.TickCount64 + (long)lifetime.TotalMilliseconds);

    /// <summary>Removes the hook. Safe from any thread and more than once.</summary>
    public void Stop()
    {
        _stopped = true;
        Unhook();
        var thread = Volatile.Read(ref _threadId);
        if (thread != 0) Native.PostThreadMessage(thread, Native.WmQuit, IntPtr.Zero, IntPtr.Zero);
    }

    private void Unhook()
    {
        var handle = Interlocked.Exchange(ref _handle, IntPtr.Zero);
        if (handle != IntPtr.Zero) Native.UnhookWindowsHookEx(handle);
    }

    private void Run()
    {
        Native.PeekMessage(out _, IntPtr.Zero, 0, 0, 0); // creates the queue before anyone posts to it
        Volatile.Write(ref _threadId, Native.GetCurrentThreadId());
        var held = new List<int>();
        for (var vk = 8; vk < 256; vk++)
            // 0x10-0x12 are the side-less Shift/Ctrl/Alt codes; the hook reports the left/right ones.
            if (vk is < 0x10 or > 0x12 && Native.GetAsyncKeyState(vk) < 0) held.Add(vk);
        _filter = new KeyFilter(held);
        _since.Start();
        if (!_stopped)
            Volatile.Write(ref _handle, Native.SetWindowsHookEx(Native.WhKeyboardLl, _proc, Native.GetModuleHandle(null), 0));
        _ready.Set();
        while (!_stopped && Native.GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
        Unhook();
    }

    private IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && !_stopped && Environment.TickCount64 < Interlocked.Read(ref _expiresAt))
        {
            var key = Marshal.PtrToStructure<Native.KbdLlHookStruct>(lParam);
            var isDown = (int)wParam is Native.WmKeyDown or Native.WmSysKeyDown;
            if (_filter.Swallow((int)key.VkCode, isDown, (key.Flags & Native.LlkhfAltDown) != 0, _since.Elapsed))
                return 1;
        }
        return Native.CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }
}
