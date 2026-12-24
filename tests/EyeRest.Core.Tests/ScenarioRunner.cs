using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using EyeRest.Contracts;

namespace EyeRest.Core.Tests;

/// <summary>Runs one scenario from spec/scenarios (format in its README.md).</summary>
internal sealed class ScenarioRunner
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly bool _oneSecondTicks;
    private readonly List<HistoryEvent> _records = [];
    private readonly List<bool> _closed = [];
    private AppSettings _settings = new();
    private BreakEngine _engine = null!;
    private DateTimeOffset _now;
    private int _activeSeconds;

    private ScenarioRunner(bool oneSecondTicks) => _oneSecondTicks = oneSecondTicks;

    public static void Run(JsonObject scenario, bool oneSecondTicks) => new ScenarioRunner(oneSecondTicks).Execute(scenario);

    private void Execute(JsonObject scenario)
    {
        _now = Time(scenario["start"]!);
        if (scenario["settings"] is JsonObject overrides) Override(overrides);
        Create(scenario["saved"] is JsonObject saved ? ReadState(saved) : null);

        var checksEvents = false;
        var index = 0;
        foreach (var node in scenario["steps"]!.AsArray())
        {
            var step = node!.AsObject();
            index++;
            Apply(step);
            if (step["expect"] is not JsonObject expect) continue;
            checksEvents |= expect.ContainsKey("events");
            Check(expect, $"step {index} {step.ToJsonString()}");
        }
        if (checksEvents) Assert.Empty(_records);
    }

    private void Apply(JsonObject step)
    {
        var type = step["type"] is { } t ? Parse<BreakType>(t) : (BreakType?)null;
        switch ((string)step["do"]!)
        {
            case "advance": Advance(Seconds(step["seconds"]!)); break;
            case "away":
                var away = Seconds(step["seconds"]!);
                _now += away;
                _engine.ReturnFromAway(away, _now);
                break;
            case "restart":
                var state = _engine.ExportState(_now);
                _now += Seconds(step["offSeconds"]!);
                Create(state);
                break;
            case "start": _engine.StartBreak(type!.Value, _now); break;
            case "skip": _engine.Skip(_now); break;
            case "snooze": _engine.Snooze(_now); break;
            case "pause": _engine.Pause(type, Parse<PauseKind>(step["kind"]!), _now); break;
            case "busy": _engine.SetBusy((bool)step["on"]!); break;
            case "typing": _engine.SetTyping((bool)step["on"]!); break;
            case "resume": _engine.Resume(type, _now); break;
            case "updateSettings":
                Override(step["settings"]!.AsObject());
                _engine.UpdateSettings(_settings);
                break;
            case "shiftClock": _now += Seconds(step["seconds"]!); break;
            case "setClock": _now = Time(step["to"]!); break;
            case "check": break;
            default: Assert.Fail($"Unknown step {step.ToJsonString()}"); break;
        }
    }

    private void Advance(TimeSpan total)
    {
        var chunk = _oneSecondTicks ? TimeSpan.FromSeconds(1) : total;
        do
        {
            var delta = total < chunk ? total : chunk;
            total -= delta;
            _now += delta;
            _engine.Tick(delta, _now);
        }
        while (total > TimeSpan.Zero);
    }

    private void Create(EngineState? saved)
    {
        _engine = new BreakEngine(_settings, saved, _now);
        _engine.BreakClosed += _closed.Add;
        _engine.Recorded += e =>
        {
            if (e is ActiveRecord active) _activeSeconds += active.Seconds;
            else _records.Add(e);
        };
    }

    private void Override(JsonObject overrides)
    {
        foreach (var (key, value) in overrides)
        {
            var type = Enum.Parse<BreakType>(key, true);
            var old = _settings.For(type);
            var o = value!.AsObject();
            var updated = new BreakTypeSettings(
                (bool?)o["enabled"] ?? old.Enabled,
                (int?)o["intervalSeconds"] ?? old.IntervalSeconds,
                (int?)o["lengthSeconds"] ?? old.LengthSeconds);
            _settings = type switch
            {
                BreakType.Eye => _settings with { Eye = updated },
                BreakType.Move => _settings with { Move = updated },
                _ => _settings with { Long = updated },
            };
        }
        Assert.Empty(_settings.Validate());
    }

    private static EngineState ReadState(JsonObject saved) => new()
    {
        ActiveSeconds = saved["activeSeconds"]?.AsObject()
            .ToDictionary(p => Enum.Parse<BreakType>(p.Key, true), p => (double)p.Value!) ?? new(),
        Pauses = saved["pauses"]?.AsObject().ToDictionary(
            p => Enum.Parse<BreakType>(p.Key, true),
            p => new PauseState(p.Value!["until"] is { } until ? Time(until) : null)) ?? new(),
        LastHeartbeat = saved["lastHeartbeat"] is { } last ? Time(last) : null,
    };

    private void Check(JsonObject expect, string where)
    {
        var snapshot = _engine.GetSnapshot();
        foreach (var (key, value) in expect)
        {
            var at = $"{where}: {key}";
            switch (key)
            {
                case "current":
                    Match(value, snapshot.Current is not { } c ? null : new JsonObject
                    {
                        ["type"] = Name(c.Type), ["source"] = Name(c.Source),
                        ["elapsedSeconds"] = c.Elapsed.TotalSeconds, ["lengthSeconds"] = c.Length.TotalSeconds,
                    }, at);
                    break;
                case "next":
                    Match(value, snapshot.NextType is not { } n ? null : new JsonObject
                    {
                        ["type"] = Name(n), ["inSeconds"] = snapshot.NextIn!.Value.TotalSeconds,
                    }, at);
                    break;
                case "snoozed":
                    Match(value, snapshot.SnoozedType is not { } s ? null : new JsonObject
                    {
                        ["type"] = Name(s), ["remainingSeconds"] = snapshot.SnoozeRemaining!.Value.TotalSeconds,
                    }, at);
                    break;
                case "held":
                    Assert.True((bool)value! == snapshot.Held, $"{at}: got {snapshot.Held}");
                    break;
                case "typing":
                    Assert.True((bool)value! == snapshot.Typing, $"{at}: got {snapshot.Typing}");
                    break;
                case "remaining":
                    Match(value, ByType(snapshot, t => t.Remaining?.TotalSeconds), at);
                    break;
                case "paused":
                    Match(value, ByType(snapshot, t => t.Pause is not null), at);
                    break;
                case "pausedUntil":
                    foreach (var (name, until) in value!.AsObject())
                    {
                        var status = snapshot.Types[(int)Enum.Parse<BreakType>(name, true)];
                        Assert.True(Time(until!) == status.Pause?.Until, $"{at}.{name}: got {status.Pause?.Until:o}");
                    }
                    break;
                case "events":
                    var wanted = value!.AsArray();
                    var got = _records.Select(Describe).ToList();
                    Assert.True(wanted.Count == got.Count, $"{at}: got [{string.Join(", ", got.Select(g => g.ToJsonString()))}]");
                    for (var i = 0; i < got.Count; i++) Match(wanted[i], got[i], $"{at}[{i}]");
                    _records.Clear();
                    break;
                case "closed":
                    Assert.True(value!.AsArray().Select(v => (bool)v!).SequenceEqual(_closed), $"{at}: got [{string.Join(", ", _closed)}]");
                    _closed.Clear();
                    break;
                case "activeSeconds":
                    Assert.True((int)value! == _activeSeconds, $"{at}: got {_activeSeconds}");
                    break;
                default:
                    Assert.Fail($"{at}: unknown expectation");
                    break;
            }
        }
    }

    private static JsonObject Describe(HistoryEvent e) => e switch
    {
        BreakRecord b => new JsonObject
        {
            ["kind"] = "break", ["type"] = Name(b.Type), ["outcome"] = Name(b.Outcome), ["source"] = Name(b.Source),
            ["elapsedSeconds"] = b.ElapsedSeconds, ["lengthSeconds"] = b.LengthSeconds,
        },
        SnoozeRecord s => new JsonObject { ["kind"] = "snooze", ["type"] = Name(s.Type) },
        _ => throw new InvalidOperationException(e.ToString()),
    };

    private static JsonObject ByType<T>(EngineSnapshot snapshot, Func<TypeStatus, T> value) =>
        new(snapshot.Types.Select(t => KeyValuePair.Create(Name(t.Type), JsonSerializer.SerializeToNode(value(t), Json))));

    /// <summary>Every field listed in expected must be equal; numbers compare by value.</summary>
    private static void Match(JsonNode? expected, JsonNode? actual, string at)
    {
        var message = $"{at}: expected {expected?.ToJsonString() ?? "null"}, got {actual?.ToJsonString() ?? "null"}";
        if (expected is JsonObject fields)
        {
            Assert.True(actual is JsonObject, message);
            foreach (var (key, value) in fields)
            {
                Assert.True(actual!.AsObject().ContainsKey(key), message);
                Match(value, actual[key], $"{at}.{key}");
            }
            return;
        }
        if (expected is null || actual is null)
        {
            Assert.True(expected is null && actual is null, message);
            return;
        }
        var kind = expected.GetValueKind();
        var equal = kind == JsonValueKind.Number
            ? actual.GetValueKind() == kind && Number(expected) == Number(actual)
            : expected.ToJsonString() == actual.ToJsonString();
        Assert.True(equal, message);
    }

    private static double Number(JsonNode node) => double.Parse(node.ToJsonString(), CultureInfo.InvariantCulture);
    private static TimeSpan Seconds(JsonNode node) => TimeSpan.FromSeconds(Number(node));
    private static DateTimeOffset Time(JsonNode node) => DateTimeOffset.Parse((string)node!, CultureInfo.InvariantCulture);
    private static T Parse<T>(JsonNode node) where T : struct, Enum => Enum.Parse<T>((string)node!, true);
    private static string Name<T>(T value) where T : struct, Enum => value.ToString().ToLowerInvariant();
}
