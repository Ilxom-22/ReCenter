using EyeRest.Contracts;
using EyeRest.Data;

namespace EyeRest.Data.Tests;

public sealed class HistoryStoreTests : TempStore
{
    private static readonly DateTimeOffset At = new(2026, 3, 1, 10, 0, 0, TimeSpan.FromHours(5));

    private string Events => FilePath("events.jsonl");

    [Fact]
    public void EveryRecordTypeAndEnumValueRoundTrips()
    {
        var written = new List<HistoryEvent>();
        foreach (var type in Enum.GetValues<BreakType>())
        {
            foreach (var outcome in Enum.GetValues<BreakOutcome>())
                foreach (var source in Enum.GetValues<BreakSource>())
                    written.Add(new BreakRecord(At.AddSeconds(written.Count), type, outcome, source, 25, 50));
            written.Add(new SnoozeRecord(At.AddSeconds(written.Count), type));
        }
        written.Add(new ActiveRecord(At.AddSeconds(written.Count), 60));
        written.ForEach(Store.Append);

        var loaded = Store.LoadHistory();
        Assert.Equal(written, loaded);
        Assert.All(loaded, e => Assert.Equal(At.Offset, e.At.Offset));
    }

    [Fact]
    public void LinesAreCompactCamelCaseWithKind()
    {
        Store.Append(new BreakRecord(At, BreakType.Move, BreakOutcome.Partial, BreakSource.Away, 200, 300));
        Store.Append(new ActiveRecord(At, 60));
        var lines = File.ReadAllText(Events).Split('\n');
        Assert.Equal(3, lines.Length);
        Assert.StartsWith("{\"kind\":\"break\",", lines[0]);
        Assert.Contains("\"type\":\"move\",\"outcome\":\"partial\",\"source\":\"away\",\"elapsedSeconds\":200", lines[0]);
        Assert.StartsWith("{\"kind\":\"active\",", lines[1]);
        Assert.Equal("", lines[2]);
    }

    [Fact]
    public void AppendAfterCutOffLineStartsANewLine()
    {
        Store.Append(new ActiveRecord(At, 1));
        File.AppendAllText(Events, "{\"kind\":\"active\",\"at\":\"2026-0");
        Store.Append(new ActiveRecord(At, 2));
        Store.Append(new ActiveRecord(At, 3));

        Assert.Equal([1, 2, 3], Store.LoadHistory().Cast<ActiveRecord>().Select(a => a.Seconds));
        Assert.DoesNotContain("\n\n", File.ReadAllText(Events));
    }

    [Fact]
    public void UnreadableLinesAreSkippedAndTheFileIsKept()
    {
        const string at = "\"at\":\"2026-03-01T10:00:00+05:00\"";
        string[] bad =
        [
            "", "null", "[]", "garbage", "\0\0\0\0",
            $"{{{at},\"seconds\":5}}",
            $"{{\"kind\":\"nap\",{at}}}",
            "{\"kind\":\"active\",\"seconds\":5}",
            $"{{\"kind\":\"active\",{at}}}",
            $"{{\"kind\":\"active\",{at},\"seconds\":-5}}",
            $"{{\"kind\":\"snooze\",{at},\"type\":\"nap\"}}",
            $"{{\"kind\":\"snooze\",{at},\"type\":1}}",
            $"{{\"kind\":\"snooze\",{at},\"type\":\"7\"}}",
        ];
        File.WriteAllText(Events, string.Join("\n", bad) + "\n");
        Store.Append(new ActiveRecord(At, 7));

        Assert.Equal([new ActiveRecord(At, 7)], Store.LoadHistory());
        Assert.True(File.Exists(Events));
        Assert.Empty(SetAside("events.jsonl"));
    }

    [Fact]
    public void KindNeedNotBeFirst()
    {
        File.WriteAllText(Events, "{\"seconds\":5,\"at\":\"2026-03-01T10:00:00+05:00\",\"kind\":\"active\"}\r\n");
        Assert.Equal([new ActiveRecord(At, 5)], Store.LoadHistory());
    }

    [Fact]
    public void HistoryIsReturnedOldestFirst()
    {
        Store.Append(new ActiveRecord(At.AddMinutes(1), 2));
        Store.Append(new ActiveRecord(At, 1));
        Assert.Equal([1, 2], Store.LoadHistory().Cast<ActiveRecord>().Select(a => a.Seconds));
    }

    [Fact]
    public void EmptyHistoryFileGivesNothing()
    {
        File.WriteAllText(Events, "");
        Assert.Empty(Store.LoadHistory());
        Store.Append(new ActiveRecord(At, 1));
        Assert.StartsWith("{", File.ReadAllText(Events));
    }

    [Fact]
    public void DeleteHistoryRemovesOnlyTheEvents()
    {
        Store.DeleteHistory();
        Store.SaveSettings(new AppSettings());
        Store.SaveState(new EngineState());
        Store.Append(new ActiveRecord(At, 1));
        Store.DeleteHistory();
        Assert.Empty(Store.LoadHistory());
        Assert.Equal(["settings.json", "state.json"], Directory.GetFiles(Root).Select(Path.GetFileName).Order());
    }
}
