using EyeRest.Contracts;

namespace UiDemo;

internal sealed class FakeController : IAppController
{
    private readonly string _state;
    private int _seconds;

    public FakeController(string state)
    {
        _state = state;
        Snapshot = MakeSnapshot();
        Stats = MakeStats();
        if (state is "held" or "waiting") Busy = new BusyStatus(BusyReason.Microphone, "Microsoft Teams");
    }

    public AppSettings Settings { get; set; } = new();
    public EngineSnapshot Snapshot { get; set; }
    public DashboardStats Stats { get; set; }
    public BusyStatus? Busy { get; set; }
    public List<string> Calls { get; } = [];
    public event Action? Changed;

    public void Raise() => Changed?.Invoke();

    public void Advance()
    {
        _seconds++;
        Snapshot = MakeSnapshot();
        Raise();
    }

    public void StartBreak(BreakType type) => Calls.Add($"start {type}");

    public void Pause(BreakType? type, PauseKind kind) => Calls.Add($"pause {type?.ToString() ?? "all"} {kind}");

    public void Resume(BreakType? type) => Calls.Add($"resume {type?.ToString() ?? "all"}");

    public IReadOnlyList<string> ApplySettings(AppSettings settings)
    {
        var errors = settings.Validate();
        if (errors.Count > 0) return errors;
        Settings = settings;
        Calls.Add("apply");
        Raise();
        return errors;
    }

    public bool DeleteHistory() { Calls.Add("delete"); return true; }

    public IReadOnlyList<ChosenApp> OpenApps() => [new("blender", "Blender"), new("WINWORD", "Microsoft Word"), new("my_app", "my_app")];

    public void Quit() => Calls.Add("quit");

    /// <summary>Made-up history run through the real calculator, always the same.</summary>
    public RangeStats GetRange(StatsRange range)
    {
        var now = DateTimeOffset.Now;
        var history = new List<HistoryEvent>();
        var random = new Random(1);
        for (var day = _state == "empty" ? -1 : 400; day >= 0; day--)
        {
            var noon = new DateTimeOffset(DateTime.Today.AddDays(-day).AddMinutes(1));
            if (noon.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            history.Add(new ActiveRecord(noon, 3600 * random.Next(4, 8)));
            for (var i = 0; i < 18; i++)
            {
                var type = i % 9 == 8 ? BreakType.Long : i % 3 == 2 ? BreakType.Move : BreakType.Eye;
                var taken = random.Next(100) < (_state == "low" ? 45 : type == BreakType.Move ? 55 : 80);
                history.Add(new BreakRecord(noon, type, taken ? BreakOutcome.Full : BreakOutcome.Skipped, BreakSource.Scheduled, 50, 50));
            }
        }
        return new EyeRest.Data.StatsCalculator().ComputeRange(history, range, now, TimeZoneInfo.Local);
    }

    private EngineSnapshot MakeSnapshot()
    {
        var until = new DateTimeOffset(DateTime.Today.AddHours(14.5));
        TypeStatus Status(BreakType type, int seconds)
        {
            var enabled = !(_state == "disabled" || (_state == "partpaused" && type == BreakType.Long));
            var pause = _state == "paused" ? new PauseState(until)
                : _state == "partpaused" && type == BreakType.Move ? new PauseState(null) : null;
            var remaining = enabled && pause is null ? TimeSpan.FromSeconds(Math.Max(0, seconds - _seconds)) : (TimeSpan?)null;
            return new TypeStatus(type, enabled, pause, remaining);
        }

        TypeStatus[] types = [Status(BreakType.Eye, _state == "waiting" ? 0 : 754), Status(BreakType.Move, 2530), Status(BreakType.Long, 7860)];
        var next = types.FirstOrDefault(t => t.Remaining is not null);
        return new EngineSnapshot(types, next?.Type, next?.Remaining, null,
            _state == "snoozed" ? BreakType.Move : null,
            _state == "snoozed" ? TimeSpan.FromSeconds(Math.Max(0, 272 - _seconds)) : null,
            _state is "held" or "waiting");
    }

    private DashboardStats MakeStats()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var empty = _state is "empty";
        double?[] percent = empty ? new double?[7] : _state == "low" ? [40, 50, null, 45, 50, 40, 50] : [85, 92, null, 0, 64, 78, 78];
        var days = percent.Select((p, i) => new DayStats(today.AddDays(i - 6),
            p is null ? TimeSpan.Zero : TimeSpan.FromMinutes(260 + 37 * i),
            p is null ? 0 : (int)Math.Round(p.Value / 10), p is null ? 0 : 10, p)).ToList();
        var none = new TypeCounts(0, 0, 0);
        if (empty)
            return new DashboardStats(TimeSpan.Zero, none, none, none, 0, TimeSpan.Zero, null, days, TimeSpan.Zero, 0, []);
        string[] attention = _state == "attention"
            ? ["You haven't stood up for 1:25 h of screen time.",
               "Your longest stretch without a break today was 40 min of screen time.",
               "You snoozed 3 times in the last 2:00 h."]
            : [];
        return new DashboardStats(TimeSpan.FromMinutes(325), new(9, 2, 2), new(3, 0, 1), new(1, 0, 0), 3,
            TimeSpan.FromMinutes(52), TimeSpan.FromMinutes(85), days, TimeSpan.FromMinutes(338), 2, attention);
    }
}
