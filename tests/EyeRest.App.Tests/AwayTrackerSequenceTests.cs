using System.Reflection;

namespace EyeRest.App.Tests;

/// <summary>AwayTracker is internal and this project is not a friend assembly, so it is driven by reflection.</summary>
public class AwayTrackerSequenceTests
{
    private sealed class Tracker
    {
        private static readonly Assembly Platform = typeof(Platform.Chime).Assembly;
        private static readonly Type Kind = Platform.GetType("EyeRest.Platform.AwayTracker", true)!;
        private static readonly Type Signal = Platform.GetType("EyeRest.Platform.AwaySignal", true)!;
        private readonly object _inner;
        private double _now;
        public readonly List<double> Absences = [];
        public double Active;

        public Tracker(bool lockCounts = true) => _inner = Activator.CreateInstance(Kind, TimeSpan.Zero, lockCounts)!;

        public Tracker At(double t, string signal)
        {
            _now = t;
            var result = Kind.GetMethod("Process")!.Invoke(_inner, [TimeSpan.FromSeconds(t), Enum.Parse(Signal, signal)])!;
            var type = result.GetType();
            if (type.GetProperty("Returned")!.GetValue(result) is TimeSpan away) Absences.Add(away.TotalSeconds);
            if (type.GetProperty("Beat")!.GetValue(result) is TimeSpan beat) Active += beat.TotalSeconds;
            return this;
        }

        public Tracker Ticks(double until)
        {
            while (_now + 1 <= until) At(_now + 1, "Tick");
            return this;
        }
    }

    [Fact]
    public void Lock_display_off_sleep_brief_wakes_unlock_is_one_absence()
    {
        var t = new Tracker().Ticks(100).At(100, "Lock").Ticks(160).At(160, "DisplayOff").Ticks(170);
        t.At(2000, "Tick").Ticks(2020).At(9000, "Tick").Ticks(9030);
        t.At(30000, "Tick").At(30001, "DisplayOn").Ticks(30010).At(30010, "Unlock").Ticks(30020);
        Assert.Equal([29910.0], t.Absences);
        Assert.Equal(110, t.Active);
    }

    [Fact]
    public void Modern_standby_without_lock_is_one_absence()
    {
        var t = new Tracker().Ticks(100).At(100, "DisplayOff").Ticks(105).At(3000, "Tick").Ticks(3030)
            .At(8000, "Tick").At(8001, "DisplayOn").Ticks(8010);
        var away = Assert.Single(t.Absences);
        Assert.InRange(away, 7890, 7900);
    }

    [Fact]
    public void Lock_without_sleep_is_one_absence()
    {
        var t = new Tracker().Ticks(10).At(10, "Lock").Ticks(400).At(400, "Unlock");
        Assert.Equal([390.0], t.Absences);
    }

    [Fact]
    public void Sleep_without_lock_is_one_absence()
    {
        var t = new Tracker().Ticks(10).At(10, "Suspend").At(1000, "Resume").Ticks(1100);
        Assert.Equal([990.0], t.Absences);
    }

    [Fact]
    public void Lock_not_counting_only_the_sleep_is_an_absence()
    {
        var t = new Tracker(false).Ticks(10).At(10, "Lock").Ticks(100).At(100, "DisplayOff").At(5000, "Tick")
            .At(5001, "DisplayOn").At(5005, "Unlock").Ticks(5010);
        var away = Assert.Single(t.Absences);
        Assert.InRange(away, 4895, 4905);
    }

    /// <summary>T7 "overnight: one, not several". A maintenance wake longer than 60 s with the display still off.
    /// Whether Windows lets the app run that long in standby depends on the machine.</summary>
    [Fact]
    public void A_long_maintenance_wake_does_not_split_the_night()
    {
        var t = new Tracker(false).Ticks(100).At(100, "DisplayOff").At(3000, "Tick").Ticks(3090)
            .At(30000, "Tick").At(30001, "DisplayOn").Ticks(30010);
        Assert.Single(t.Absences);
    }
}
