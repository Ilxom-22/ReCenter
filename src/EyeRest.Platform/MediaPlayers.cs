using System.Runtime.InteropServices;
using EyeRest.Contracts;

namespace EyeRest.Platform;

/// <summary>Pauses and continues whatever shows up in Windows' own media controls (browsers, Spotify and so on).
/// The Windows Runtime is called directly: the managed wrapper would add a 25 MB package for four calls.</summary>
public sealed unsafe class MediaPlayers : IMediaPlayers
{
    private const int Playing = 4, Paused = 5;
    // Positions in each interface's method table, from Windows.Media.winmd.
    private const int RequestAsync = 6, GetSessions = 7, GetAt = 6, Size = 7, AppId = 6, PlaybackInfo = 9, TryPlay = 10, TryPause = 11,
        Status = 7, AsyncStatus = 7, GetResults = 8;

    private readonly object _gate = new();
    private readonly List<string> _paused = []; // used on the queue only
    private Task _queue = Task.CompletedTask;

    public void Pause() => Enqueue(() => ForEach((session, app, status) =>
    {
        if (status == Playing && Ask(session, TryPause) && !_paused.Contains(app)) _paused.Add(app);
    }));

    public void Resume() => Enqueue(() =>
    {
        if (_paused.Count == 0) return;
        ForEach((session, app, status) =>
        {
            if (status == Paused && _paused.Contains(app)) Ask(session, TryPlay);
        });
        _paused.Clear();
    });

    public void Forget() => Enqueue(_paused.Clear);

    /// <summary>For tests: done with everything asked for so far.</summary>
    internal Task Idle { get { lock (_gate) return _queue; } }

    // One after another, away from the UI: another app may take its time to answer.
    private void Enqueue(Action work)
    {
        lock (_gate)
            _queue = _queue.ContinueWith(_ =>
            {
                try { work(); }
                catch (COMException) { } // a player that closes or refuses is simply left alone
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    private delegate void Visit(IntPtr session, string app, int status);

    private static void ForEach(Visit visit)
    {
        var id = new Guid("2050c4ee-11a0-57de-aed7-c97c70338245");
        const string name = "Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager";
        Check(WindowsCreateString(name, name.Length, out var text));
        IntPtr factory = 0, request = 0, manager = 0, sessions = 0;
        try
        {
            Check(RoGetActivationFactory(text, ref id, out factory));
            request = Get(factory, RequestAsync);
            if (!Wait(request)) return;
            manager = Get(request, GetResults);
            sessions = Get(manager, GetSessions);
            uint count;
            Check(((delegate* unmanaged<IntPtr, uint*, int>)Method(sessions, Size))(sessions, &count));
            for (uint i = 0; i < count; i++)
            {
                IntPtr session = 0, info = 0;
                try
                {
                    Check(((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)Method(sessions, GetAt))(sessions, i, &session));
                    info = Get(session, PlaybackInfo);
                    int status;
                    Check(((delegate* unmanaged<IntPtr, int*, int>)Method(info, Status))(info, &status));
                    visit(session, App(session), status);
                }
                catch (COMException) { } // the next player may be fine
                finally { Release(info); Release(session); }
            }
        }
        finally
        {
            Release(sessions); Release(manager); Release(request); Release(factory);
            WindowsDeleteString(text);
        }
    }

    private static string App(IntPtr session)
    {
        var text = Get(session, AppId);
        try { return new string(WindowsGetStringRawBuffer(text, out var length), 0, (int)length); }
        finally { WindowsDeleteString(text); }
    }

    /// <summary>True when the player did as asked.</summary>
    private static bool Ask(IntPtr session, int what)
    {
        var request = Get(session, what);
        try
        {
            if (!Wait(request)) return false;
            byte done;
            Check(((delegate* unmanaged<IntPtr, byte*, int>)Method(request, GetResults))(request, &done));
            return done != 0;
        }
        finally { Release(request); }
    }

    private static bool Wait(IntPtr request)
    {
        var id = new Guid("00000036-0000-0000-C000-000000000046"); // IAsyncInfo
        Check(Marshal.QueryInterface(request, in id, out var info));
        try
        {
            for (var i = 0; i < 200; i++)
            {
                int status;
                Check(((delegate* unmanaged<IntPtr, int*, int>)Method(info, AsyncStatus))(info, &status));
                if (status != 0) return status == 1;
                Thread.Sleep(10);
            }
            return false;
        }
        finally { Release(info); }
    }

    private static void* Method(IntPtr instance, int index) => (*(void***)instance)[index];

    private static IntPtr Get(IntPtr instance, int index)
    {
        IntPtr result;
        Check(((delegate* unmanaged<IntPtr, IntPtr*, int>)Method(instance, index))(instance, &result));
        return result == 0 ? throw new COMException("nothing returned") : result;
    }

    private static void Check(int result)
    {
        if (result < 0) throw new COMException("Windows media controls", result);
    }

    private static void Release(IntPtr instance)
    {
        if (instance != 0) Marshal.Release(instance);
    }

    [DllImport("combase.dll", CharSet = CharSet.Unicode)] private static extern int WindowsCreateString(string text, int length, out IntPtr result);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(IntPtr text);
    [DllImport("combase.dll")] private static extern char* WindowsGetStringRawBuffer(IntPtr text, out uint length);
    [DllImport("combase.dll")] private static extern int RoGetActivationFactory(IntPtr name, ref Guid id, out IntPtr factory);
}
