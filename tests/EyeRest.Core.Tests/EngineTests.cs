using EyeRest.Contracts;

namespace EyeRest.Core.Tests;

/// <summary>What the scenario files cannot express.</summary>
public class EngineTests
{
    private static readonly DateTimeOffset Start = new(2026, 3, 2, 9, 0, 0, TimeSpan.FromHours(1));

    private static (BreakEngine Engine, List<string> Log) Create(EngineState? saved = null)
    {
        var engine = new BreakEngine(new AppSettings(), saved, Start);
        var log = new List<string>();
        engine.BreakStarted += b => log.Add($"started {b.Type} {b.Source}");
        engine.BreakClosed += finished => log.Add($"closed {finished}");
        engine.Recorded += e => log.Add(e.ToString()!);
        return (engine, log);
    }

    private static void Run(BreakEngine engine, TimeSpan total, TimeSpan step)
    {
        for (var done = TimeSpan.Zero; done < total;)
        {
            var delta = total - done < step ? total - done : step;
            done += delta;
            engine.Tick(delta, Start + done);
        }
    }

    private static void AssertSameState(EngineState a, EngineState b)
    {
        Assert.Equal(a.ActiveSeconds.OrderBy(p => p.Key), b.ActiveSeconds.OrderBy(p => p.Key));
        Assert.Equal(a.Pauses.OrderBy(p => p.Key), b.Pauses.OrderBy(p => p.Key));
        Assert.Equal(a.LastHeartbeat, b.LastHeartbeat);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(970)]
    [InlineData(7300)]
    [InlineData(100_000)]
    public void One_huge_tick_equals_many_small_ones(int stepMilliseconds)
    {
        var total = TimeSpan.FromHours(8);
        var (huge, hugeLog) = Create();
        var (small, smallLog) = Create();
        huge.Pause(BreakType.Move, PauseKind.Hours2, Start);
        small.Pause(BreakType.Move, PauseKind.Hours2, Start);

        Run(huge, total, total);
        Run(small, total, TimeSpan.FromMilliseconds(stepMilliseconds));

        Assert.Contains(hugeLog, line => line.StartsWith("started Long"));
        Assert.Equal(hugeLog, smallLog);
        AssertSameState(huge.ExportState(Start + total), small.ExportState(Start + total));
        Assert.Equal(hugeLog, smallLog);
    }

    [Fact]
    public void Saved_state_round_trips()
    {
        var (first, _) = Create();
        first.Pause(BreakType.Long, PauseKind.UntilResumed, Start);
        first.Pause(BreakType.Move, PauseKind.Hour1, Start);
        Run(first, TimeSpan.FromSeconds(700.5), TimeSpan.FromSeconds(1));
        var now = Start + TimeSpan.FromSeconds(700.5);
        var saved = first.ExportState(now);

        var second = new BreakEngine(new AppSettings(), saved, now);

        AssertSameState(saved, second.ExportState(now));
        Assert.Equal(700.5, saved.ActiveSeconds[BreakType.Eye]);
        Assert.Equal(now, saved.LastHeartbeat);
        Assert.Equal(first.GetSnapshot().Types, second.GetSnapshot().Types);
    }

    [Fact]
    public void Events_of_a_break_come_in_order()
    {
        var (engine, log) = Create();
        Run(engine, TimeSpan.FromSeconds(1280), TimeSpan.FromSeconds(1280));

        var due = Start.AddSeconds(1200);
        var expected = Enumerable.Range(1, 20)
            .Select(minute => new ActiveRecord(Start.AddMinutes(minute), 60).ToString())
            .Append("started Eye Scheduled")
            .Append("closed True")
            .Append(new BreakRecord(due.AddSeconds(50), BreakType.Eye, BreakOutcome.Full, BreakSource.Scheduled, 50, 50).ToString());
        Assert.Equal(expected, log);
    }

    [Fact]
    public void Remaining_active_time_is_recorded_before_a_break_starts()
    {
        var (engine, log) = Create();
        Run(engine, TimeSpan.FromSeconds(30.5), TimeSpan.FromSeconds(1));
        var now = Start.AddSeconds(30.5);

        engine.StartBreak(BreakType.Eye, now);
        engine.Skip(now);

        Assert.Equal(
            [
                new ActiveRecord(now, 30).ToString(),
                "started Eye Manual",
                "closed False",
                new BreakRecord(now, BreakType.Eye, BreakOutcome.Skipped, BreakSource.Manual, 0, 50).ToString(),
            ],
            log);
    }

    [Fact]
    public void Active_time_before_an_absence_is_dated_when_the_absence_began()
    {
        var (engine, log) = Create();
        Run(engine, TimeSpan.FromSeconds(90), TimeSpan.FromSeconds(1));
        log.Clear();
        var back = Start.AddSeconds(90 + 600);

        engine.ReturnFromAway(TimeSpan.FromSeconds(600), back);

        Assert.Equal(
            [
                new ActiveRecord(Start.AddSeconds(90), 30).ToString(),
                new BreakRecord(back, BreakType.Move, BreakOutcome.Full, BreakSource.Away, 600, 300).ToString(),
            ],
            log);
    }

    [Fact]
    public void Fractions_of_a_second_are_carried_between_records()
    {
        var (engine, log) = Create();
        for (var i = 1; i <= 4; i++)
        {
            engine.Tick(TimeSpan.FromSeconds(1.5), Start.AddSeconds(1.5 * i));
            engine.ExportState(Start.AddSeconds(1.5 * i));
        }
        Assert.Equal([1, 2, 1, 2], log.Select(line => int.Parse(line.Split("Seconds = ")[1].TrimEnd(' ', '}'))));
    }

    [Fact]
    public void A_negative_away_time_counts_as_zero()
    {
        var (engine, log) = Create();
        engine.ReturnFromAway(TimeSpan.FromSeconds(-100), Start);
        Assert.Empty(log);
    }
}
