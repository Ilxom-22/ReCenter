using EyeRest.Contracts;
using EyeRest.Data;

namespace EyeRest.App.Tests;

public class LiveFindingsTests
{
    [Fact]
    public void Events_dated_at_the_calendar_limits_are_skipped()
    {
        var dir = Path.Combine(Path.GetTempPath(), "EyeRest-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new AppStore(dir);
            File.WriteAllLines(Path.Combine(dir, "events.jsonl"),
            [
                """{"kind":"active","at":"0001-01-01T00:00:00+00:00","seconds":5}""",
                """{"kind":"active","at":"2026-03-02T10:00:00+05:00","seconds":7}""",
                """{"kind":"active","at":"9999-12-31T23:00:00+00:00","seconds":5}""",
            ]);
            Assert.Equal(7, Assert.IsType<ActiveRecord>(Assert.Single(store.LoadHistory())).Seconds);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Events_recorded_while_the_file_is_locked_are_written_later_in_order()
    {
        using var r = new ControllerRig();
        r.Store.Fail = new IOException("locked");
        r.Away.Beat(600);
        Assert.Empty(r.Store.History);
        r.Store.Fail = null;
        r.Away.Beat(60);
        Assert.Equal(660, r.Store.History.OfType<ActiveRecord>().Sum(a => a.Seconds));
    }

    [Fact]
    public void A_completed_break_is_saved_at_once()
    {
        using var r = new ControllerRig();
        r.Controller.StartBreak(BreakType.Long);
        r.Away.Beat(900);
        Assert.Equal(BreakOutcome.Full, Assert.Single(r.Breaks).Outcome);
        Assert.Equal(0, r.Store.State!.ActiveSeconds[BreakType.Long]);
        var saves = r.Store.StateSaves;
        r.Away.Beat(1);
        Assert.Equal(saves, r.Store.StateSaves);
    }
}
