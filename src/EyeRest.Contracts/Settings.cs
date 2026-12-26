using System.Diagnostics;

namespace EyeRest.Contracts;

/// <summary>Ordered by size: a larger value covers every smaller one (PRD T3, T4).</summary>
public enum BreakType { Eye = 0, Move = 1, Long = 2 }

public sealed record BreakTypeSettings(bool Enabled, int IntervalSeconds, int LengthSeconds);

/// <summary>Starts the next break from any app. The numbers never change: they are only names in settings.json.</summary>
public enum BreakShortcut { None, CtrlAltR, CtrlAltE, CtrlShiftF9 }

/// <summary>Process = the program's file name without ".exe"; it survives updates that move the program.</summary>
public sealed record ChosenApp(string Process, string Name)
{
    public static ChosenApp FromFile(string path)
    {
        string? name = null;
        try { name = FileVersionInfo.GetVersionInfo(path).FileDescription; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        var process = Path.GetFileNameWithoutExtension(path);
        return new(process, string.IsNullOrWhiteSpace(name) ? process : name.Trim());
    }

    public bool Is(string? process) => string.Equals(Process, process, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Equal when it holds the same apps in the same order, so that settings can be compared.</summary>
public sealed class ChosenApps : List<ChosenApp>
{
    public override bool Equals(object? obj) => obj is ChosenApps other && this.SequenceEqual(other);
    public override int GetHashCode() => Count;
}

public enum ColorTheme { Violet, Ocean, Forest, Rose, Amber, Graphite }

public sealed record AppSettings
{
    public BreakTypeSettings Eye { get; init; } = new(true, 20 * 60, 50);
    public BreakTypeSettings Move { get; init; } = new(true, 60 * 60, 5 * 60);
    public BreakTypeSettings Long { get; init; } = new(true, 150 * 60, 15 * 60);
    public bool StartWithWindows { get; init; } = true;
    public bool LockCountsAsBreak { get; init; } = true;
    public bool ChimeEnabled { get; init; } = true;
    public bool WaitWhileTyping { get; init; } = true;
    public bool PauseMedia { get; init; } = true;
    public BreakShortcut Shortcut { get; init; } = BreakShortcut.CtrlAltR;
    public ColorTheme Theme { get; init; }
    // Smart mode (T12): when breaks are held back.
    public bool HoldDuringCalls { get; init; } = true;
    public bool HoldDuringRecording { get; init; } = true;
    public bool HoldInFullScreen { get; init; } = true;
    /// <summary>Breaks also wait while one of these is in front.</summary>
    public ChosenApps HoldForApps { get; init; } = [];

    public BreakTypeSettings For(BreakType type) => type switch
    {
        BreakType.Eye => Eye,
        BreakType.Move => Move,
        BreakType.Long => Long,
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    /// <summary>User-facing problems; empty when valid (PRD section 1). Disabled types are checked too.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        Range("Eye break interval", Eye.IntervalSeconds, 60, 120 * 60);
        Range("Eye break length", Eye.LengthSeconds, 10, 300, "10 to 300 seconds");
        Range("Move break interval", Move.IntervalSeconds, 10 * 60, 240 * 60);
        Range("Move break length", Move.LengthSeconds, 60, 30 * 60, "1 to 30 minutes");
        Range("Long break interval", Long.IntervalSeconds, 30 * 60, 480 * 60);
        Range("Long break length", Long.LengthSeconds, 5 * 60, 60 * 60);
        if (Eye.LengthSeconds >= Move.LengthSeconds) errors.Add("The eye break must be shorter than the move break.");
        if (Move.LengthSeconds >= Long.LengthSeconds) errors.Add("The move break must be shorter than the long break.");
        if (HoldForApps.Any(a => a is null || string.IsNullOrWhiteSpace(a.Process) || a.Name is null)) errors.Add("The list of apps is damaged.");
        return errors;

        void Range(string name, int value, int min, int max, string? allowed = null)
        {
            if (value >= min && value <= max) return;
            allowed ??= TimeText.Range(TimeSpan.FromSeconds(min), TimeSpan.FromSeconds(max));
            errors.Add($"{name} must be {allowed}.");
        }
    }
}
