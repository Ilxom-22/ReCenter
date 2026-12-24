namespace EyeRest.App.Tests;

public class EngineRandomTests
{
    private sealed record Op(int Kind, long Millis, BreakType? Type, PauseKind Pause, AppSettings? Settings);

    private static AppSettings RandomSettings(Random r)
    {
        var s = new AppSettings
        {
            Eye = new(r.Next(5) > 0, 60 * r.Next(1, 31), r.Next(10, 60)),
            Move = new(r.Next(5) > 0, 60 * r.Next(10, 70), 60 * r.Next(1, 5)),
            Long = new(r.Next(5) > 0, 60 * r.Next(30, 160), 60 * r.Next(5, 15)),
        };
        Assert.Empty(s.Validate());
        return s;
    }

    private static Op RandomOp(Random r)
    {
        var kind = r.Next(100) switch { < 55 => 0, < 61 => 1, < 70 => 2, < 77 => 3, < 82 => 4, < 87 => 5, < 93 => 6, < 96 => 7, _ => 8 };
        long millis = r.Next(6) switch
        {
            0 => r.Next(0, 1500),
            1 => r.Next(1, 60) * 1000L,
            2 => r.Next(60_000, 600_000),
            3 => r.Next(600_000, 3_600_000),
            4 => 1000,
            _ => r.Next(1000) == 0 ? 86_400_000L : r.Next(1, 120_000),
        };
        BreakType? type = r.Next(4) is var t && t < 3 ? (BreakType)t : null;
        return new Op(kind, millis, type, (PauseKind)r.Next(5), kind == 7 ? RandomSettings(r) : null);
    }

    /// <summary>Runs one engine and checks invariants as it goes.</summary>
    private sealed class Run
    {
        public readonly BreakEngine Engine;
        public readonly List<string> Log = [];
        private DateTimeOffset _now = new(2026, 3, 2, 22, 0, 0, TimeSpan.FromHours(5));
        private AppSettings _settings;
        private readonly Random? _split;
        private ActiveBreak? _open;
        private long _ticked, _inBreaks, _recorded;
        public int Probes;

        public Run(AppSettings settings, Random? split)
        {
            _settings = settings;
            _split = split;
            Engine = new BreakEngine(settings, null, _now);
            Engine.BreakStarted += b =>
            {
                Assert.Null(_open);
                _open = b;
                var status = Engine.GetSnapshot().Types[(int)b.Type];
                if (b.Source == BreakSource.Scheduled)
                {
                    Assert.True(status.Enabled, $"scheduled {b.Type} while disabled");
                    Assert.True(status.Pause is null, $"scheduled {b.Type} while paused");
                }
                Log.Add($"start {b.Type} {b.Source}");
            };
            Engine.BreakClosed += full =>
            {
                Assert.NotNull(_open);
                if (full) _inBreaks += _open!.Length.Ticks;
                _open = null;
                Log.Add($"close {full}");
            };
            Engine.Recorded += e =>
            {
                if (e is ActiveRecord a) { Assert.True(a.Seconds > 0); _recorded += a.Seconds; }
                if (e is BreakRecord b) Assert.True(b.ElapsedSeconds >= 0 && b.LengthSeconds > 0);
                Log.Add(e.ToString()!);
            };
        }

        private void Tick(TimeSpan d)
        {
            _ticked += d.Ticks;
            if (_split is null || d == TimeSpan.Zero) { _now += d; Engine.Tick(d, _now); return; }
            var left = d.Ticks;
            var max = Math.Max(1000, d.Ticks / 7);
            while (left > 0)
            {
                var step = Math.Min(left, _split.NextInt64(max / 2, max) + 1);
                left -= step;
                _now += TimeSpan.FromTicks(step);
                Engine.Tick(TimeSpan.FromTicks(step), _now);
            }
        }

        /// <summary>For commands that may close the break without finishing it.</summary>
        private void Closing(Action command)
        {
            var elapsed = Engine.GetSnapshot().Current?.Elapsed;
            var before = _open;
            command();
            if (before is not null && _open is null) _inBreaks += elapsed!.Value.Ticks;
        }

        public void Apply(Op op)
        {
            switch (op.Kind)
            {
                case 0: Tick(TimeSpan.FromMilliseconds(op.Millis)); break;
                case 1: Engine.StartBreak(op.Type ?? BreakType.Eye, _now); break;
                case 2: Closing(() => Engine.Skip(_now)); break;
                case 3: Closing(() => Engine.Snooze(_now)); break;
                case 4: Closing(() => Engine.Pause(op.Type, op.Pause, _now)); break;
                case 5: Engine.Resume(op.Type, _now); break;
                case 6:
                    _now += TimeSpan.FromMilliseconds(op.Millis);
                    Closing(() => Engine.ReturnFromAway(TimeSpan.FromMilliseconds(op.Millis), _now));
                    break;
                case 7: _settings = op.Settings!; Engine.UpdateSettings(op.Settings!); break;
                case 8: Probe(); break;
            }
            Check();
        }

        private void Probe()
        {
            var s = Engine.GetSnapshot();
            if (s.Current is not null || s.NextType is not { } next || s.NextIn is not { } wait) return;
            if (s.Types.Any(t => t.Pause?.Until is { } u && u <= _now + wait)) return;
            if (wait > TimeSpan.Zero)
            {
                Tick(wait - TimeSpan.FromTicks(1));
                Assert.True(Engine.GetSnapshot().Current is null, $"break before predicted time ({next} in {wait})");
                Tick(TimeSpan.FromTicks(1));
            }
            else Tick(TimeSpan.Zero);
            var shown = Engine.GetSnapshot().Current;
            Assert.True(shown is not null, $"predicted {next} in {wait} did not appear");
            Assert.Equal(next, shown!.Type);
            Probes++;
        }

        private void Check()
        {
            var s = Engine.GetSnapshot();
            Assert.Equal(s.Current?.Type, _open?.Type);
            foreach (var t in s.Types) Assert.True(t.Remaining is null || t.Remaining >= TimeSpan.Zero);
            if (s.SnoozeRemaining is { } rem) Assert.InRange(rem, TimeSpan.Zero, TimeSpan.FromMinutes(5));
            if (s.Current is { } c) Assert.InRange(c.Elapsed, TimeSpan.Zero, c.Length);
        }

        public void Finish()
        {
            var state = Engine.ExportState(_now);
            Assert.All(state.ActiveSeconds.Values, v => Assert.True(v >= 0));
            var inBreaks = _inBreaks + (Engine.GetSnapshot().Current?.Elapsed.Ticks ?? 0);
            var outside = (_ticked - inBreaks) / (double)TimeSpan.TicksPerSecond;
            Assert.True(Math.Abs(outside - _recorded) <= 1.0, $"active: ticked outside breaks {outside} s, recorded {_recorded} s");
            Log.Add(string.Join(";", state.ActiveSeconds.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value:R}")));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Random_sequences_keep_the_invariants(int block)
    {
        var probes = 0;
        for (var seed = block * 500; seed < block * 500 + 500; seed++)
        {
            var r = new Random(seed);
            var settings = seed % 2 == 0 ? new AppSettings() : RandomSettings(r);
            var run = new Run(settings, null);
            var step = 0;
            try
            {
                for (; step < 150; step++) run.Apply(RandomOp(r));
                run.Finish();
            }
            catch (Exception e)
            {
                Assert.Fail($"seed {seed} step {step}: {e.Message}\n{string.Join("\n", run.Log.TakeLast(8))}");
            }
            probes += run.Probes;
        }
        Assert.True(probes > 100, $"only {probes} predictions checked");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Random_large_ticks_equal_many_small_ones(int block)
    {
        for (var seed = 10_000 + block * 300; seed < 10_300 + block * 300; seed++)
        {
            var r = new Random(seed);
            var settings = RandomSettings(r);
            var ops = Enumerable.Range(0, 100).Select(_ => RandomOp(r)).Where(o => o.Kind != 8).ToList();
            var whole = new Run(settings, null);
            var split = new Run(settings, new Random(seed + 1));
            foreach (var op in ops) { whole.Apply(op); split.Apply(op); }
            whole.Finish();
            split.Finish();
            Assert.True(whole.Log.SequenceEqual(split.Log), $"seed {seed} differs");
        }
    }
}
