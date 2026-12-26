using EyeRest.Contracts;
using EyeRest.Data;

namespace EyeRest.Data.Tests;

public sealed class DocumentStoreTests : TempStore
{
    private static readonly AppSettings Custom = new()
    {
        Eye = new(false, 30 * 60, 30),
        Move = new(true, 45 * 60, 6 * 60),
        Long = new(false, 180 * 60, 20 * 60),
        StartWithWindows = false,
        LockCountsAsBreak = false,
        ChimeEnabled = false,
        HoldForApps = [new("WINWORD", "Microsoft Word"), new("my_app", "Ünï")],
    };

    private static readonly EngineState State = new()
    {
        ActiveSeconds = new() { [BreakType.Eye] = 12.5, [BreakType.Move] = 600, [BreakType.Long] = 0 },
        Pauses = new()
        {
            [BreakType.Move] = new PauseState(null),
            [BreakType.Long] = new PauseState(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.FromHours(5))),
        },
        LastHeartbeat = new DateTimeOffset(2026, 2, 28, 23, 59, 59, 123, TimeSpan.FromHours(5)),
    };

    [Fact]
    public void ConstructorCreatesNestedDirectory()
    {
        var nested = Path.Combine(Root, "a", "b");
        _ = new AppStore(nested);
        Assert.True(Directory.Exists(nested));
    }

    [Fact]
    public void MissingFilesGiveDefaults()
    {
        Assert.Equal(new AppSettings(), Store.LoadSettings());
        Assert.Null(Store.LoadState());
        Assert.Empty(Store.LoadHistory());
        Assert.Empty(Directory.GetFiles(Root));
    }

    [Fact]
    public void SettingsRoundTripAndOverwrite()
    {
        Store.SaveSettings(new AppSettings());
        Store.SaveSettings(Custom);
        Assert.Equal(Custom, Store.LoadSettings());
        Assert.Equal(["settings.json"], Directory.GetFiles(Root).Select(Path.GetFileName));
        var text = File.ReadAllText(FilePath("settings.json"));
        Assert.Contains("\"intervalSeconds\": 1800", text);
        Assert.Contains('\n', text);
    }

    [Fact]
    public void StateRoundTripUsesStringEnums()
    {
        Store.SaveState(State);
        var loaded = Store.LoadState()!;
        Assert.Equal(State.ActiveSeconds, loaded.ActiveSeconds);
        Assert.Equal(State.Pauses, loaded.Pauses);
        Assert.Equal(State.LastHeartbeat, loaded.LastHeartbeat);
        Assert.Equal(State.LastHeartbeat!.Value.Offset, loaded.LastHeartbeat!.Value.Offset);
        Assert.Contains("\"eye\": 12.5", File.ReadAllText(FilePath("state.json")));
    }

    [Fact]
    public void EmptyStateRoundTrips()
    {
        Store.SaveState(new EngineState());
        var loaded = Store.LoadState()!;
        Assert.Empty(loaded.ActiveSeconds);
        Assert.Empty(loaded.Pauses);
        Assert.Null(loaded.LastHeartbeat);
    }

    [Fact]
    public void FileWithByteOrderMarkIsAccepted()
    {
        Store.SaveSettings(Custom);
        var path = FilePath("settings.json");
        File.WriteAllText(path, File.ReadAllText(path), new System.Text.UTF8Encoding(true));
        Assert.Equal(Custom, Store.LoadSettings());
    }

    private const string Good = """{"enabled":true,"intervalSeconds":1200,"lengthSeconds":50}""";
    private const string GoodMove = """{"enabled":true,"intervalSeconds":3600,"lengthSeconds":300}""";
    private const string GoodLong = """{"enabled":true,"intervalSeconds":9000,"lengthSeconds":900}""";

    private static string Settings(string eye) => $$"""{"eye":{{eye}},"move":{{GoodMove}},"long":{{GoodLong}}}""";

    public static TheoryData<string> DamagedSettings => new()
    {
        "", "   ", "{", "not json", "null", "[]", "5", "{}",
        $$"""{"move":{{GoodMove}},"long":{{GoodLong}}}""",
        Settings("null"),
        Settings("{}"),
        Settings("""{"intervalSeconds":1200,"lengthSeconds":50}"""),
        Settings("""{"enabled":true,"intervalSeconds":"x","lengthSeconds":50}"""),
        Settings("""{"enabled":true,"intervalSeconds":-1,"lengthSeconds":50}"""),
        Settings("""{"enabled":true,"intervalSeconds":1200,"lengthSeconds":300}"""),
    };

    [Theory]
    [MemberData(nameof(DamagedSettings))]
    public void DamagedSettingsAreSetAside(string content)
    {
        File.WriteAllText(FilePath("settings.json"), content);
        Assert.Equal(new AppSettings(), Store.LoadSettings());
        Assert.False(File.Exists(FilePath("settings.json")));
        Assert.Equal(content, File.ReadAllText(Assert.Single(SetAside("settings.json"))));
    }

    [Fact]
    public void HandWrittenValidSettingsAreAccepted()
    {
        File.WriteAllText(FilePath("settings.json"), Settings(Good));
        Assert.Equal(new AppSettings(), Store.LoadSettings());
        Assert.Empty(SetAside("settings.json"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"activeSeconds\":")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"pauses":{}}""")]
    [InlineData("""{"activeSeconds":{}}""")]
    [InlineData("""{"activeSeconds":null,"pauses":{}}""")]
    [InlineData("""{"activeSeconds":{},"pauses":null}""")]
    [InlineData("""{"activeSeconds":{},"pauses":{"eye":null}}""")]
    [InlineData("""{"activeSeconds":{"eye":-1},"pauses":{}}""")]
    [InlineData("""{"activeSeconds":{"eye":"NaN"},"pauses":{}}""")]
    [InlineData("""{"activeSeconds":{"eye":NaN},"pauses":{}}""")]
    [InlineData("""{"activeSeconds":{"eye":1e999},"pauses":{}}""")]
    [InlineData("""{"activeSeconds":{"nap":1},"pauses":{}}""")]
    [InlineData("""{"activeSeconds":{"7":1},"pauses":{}}""")]
    [InlineData("""{"activeSeconds":{},"pauses":{"9":{"until":null}}}""")]
    [InlineData("""{"activeSeconds":{},"pauses":{},"lastHeartbeat":"yesterday"}""")]
    public void DamagedStateIsSetAside(string content)
    {
        File.WriteAllText(FilePath("state.json"), content);
        Assert.Null(Store.LoadState());
        Assert.False(File.Exists(FilePath("state.json")));
        Assert.Single(SetAside("state.json"));
    }

    [Fact]
    public void RepeatedDamageKeepsEveryCopy()
    {
        for (var i = 0; i < 3; i++)
        {
            File.WriteAllText(FilePath("state.json"), "bad" + i);
            Assert.Null(Store.LoadState());
        }
        Assert.Equal(3, SetAside("state.json").Length);
    }

    [Fact]
    public void LockedFilesGiveDefaultsAndStay()
    {
        Store.SaveSettings(Custom);
        Store.SaveState(State);
        Store.Append(new SnoozeRecord(State.LastHeartbeat!.Value, BreakType.Eye));
        using (Lock("settings.json"))
        using (Lock("state.json"))
        using (Lock("events.jsonl"))
        {
            Assert.Equal(new AppSettings(), Store.LoadSettings());
            Assert.Null(Store.LoadState());
            Assert.Empty(Store.LoadHistory());
            Assert.Throws<IOException>(() => Store.SaveSettings(new AppSettings()));
            Assert.Throws<IOException>(() => Store.Append(new SnoozeRecord(default, BreakType.Eye)));
            Assert.Throws<IOException>(Store.DeleteHistory);
        }
        Assert.Equal(Custom, Store.LoadSettings());
        Assert.NotNull(Store.LoadState());
        Assert.Single(Store.LoadHistory());
        Assert.Empty(Directory.GetFiles(Root, "*.corrupt-*"));
    }

    [Fact]
    public void UnreadablePathNeverThrowsOnLoadAndSaveReportsIOException()
    {
        foreach (var name in new[] { "settings.json", "state.json", "events.jsonl" })
            Directory.CreateDirectory(FilePath(name));
        Assert.Equal(new AppSettings(), Store.LoadSettings());
        Assert.Null(Store.LoadState());
        Assert.Empty(Store.LoadHistory());
        Assert.Throws<IOException>(() => Store.SaveState(State));
        Assert.Throws<IOException>(() => Store.Append(new SnoozeRecord(default, BreakType.Eye)));
    }

    private FileStream Lock(string name) => new(FilePath(name), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
}
