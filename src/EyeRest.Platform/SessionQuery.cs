using System.Runtime.InteropServices;

namespace EyeRest.Platform;

/// <summary>What Windows says about this session right now, in case an unlock event was missed.</summary>
internal static class SessionQuery
{
    [DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW")]
    private static extern bool WTSQuerySessionInformation(IntPtr server, int session, int infoClass,
        out IntPtr buffer, out int bytes);

    [DllImport("wtsapi32.dll")] private static extern void WTSFreeMemory(IntPtr memory);

    public static SessionStatus Read()
    {
        const int currentSession = -1, sessionInfoEx = 25;
        if (!WTSQuerySessionInformation(IntPtr.Zero, currentSession, sessionInfoEx, out var buffer, out var bytes))
            return SessionStatus.Unknown;
        try
        {
            // WTSINFOEX: Level at 0; Level1 is 8-byte aligned: SessionId 8, SessionState 12, SessionFlags 16.
            if (bytes < 20 || Marshal.ReadInt32(buffer, 0) != 1) return SessionStatus.Unknown;
            return Interpret(Marshal.ReadInt32(buffer, 12), Marshal.ReadInt32(buffer, 16));
        }
        finally
        {
            WTSFreeMemory(buffer);
        }
    }

    internal static SessionStatus Interpret(int state, int flags)
    {
        const int active = 0, locked = 0, unlocked = 1;
        if (flags == locked || (flags == unlocked && state != active)) return SessionStatus.Away;
        return flags == unlocked ? SessionStatus.UnlockedActive : SessionStatus.Unknown;
    }
}
