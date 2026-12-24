using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using EyeRest.Contracts;

namespace EyeRest.Data;

/// <summary>settings.json, state.json and events.jsonl in one folder (PRD 5).</summary>
public sealed class AppStore : IAppStore
{
    private static readonly JsonSerializerOptions Compact = Options(indented: false);
    private static readonly JsonSerializerOptions Indented = Options(indented: true);

    private const double MaxCounterSeconds = 366 * 24 * 3600;

    private readonly string _settingsPath;
    private readonly string _statePath;
    private readonly string _eventsPath;

    public AppStore(string directory)
    {
        Directory.CreateDirectory(directory);
        _settingsPath = Path.Combine(directory, "settings.json");
        _statePath = Path.Combine(directory, "state.json");
        _eventsPath = Path.Combine(directory, "events.jsonl");
    }

    public AppSettings LoadSettings() =>
        LoadDocument<AppSettings>(_settingsPath, ["eye", "move", "long"], s => s.Validate().Count == 0)
        ?? new AppSettings();

    public void SaveSettings(AppSettings settings) => Replace(_settingsPath, settings);

    public EngineState? LoadState() =>
        LoadDocument<EngineState>(_statePath, ["activeSeconds", "pauses"], IsValid);

    public void SaveState(EngineState state) => Replace(_statePath, state);

    public IReadOnlyList<HistoryEvent> LoadHistory()
    {
        var events = new List<HistoryEvent>();
        var sorted = true;
        try
        {
            using var stream = new FileStream(_eventsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (reader.ReadLine() is { } line)
            {
                if (Parse(line) is not { } e) continue;
                if (events.Count > 0 && e.At < events[^1].At) sorted = false;
                events.Add(e);
            }
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            // Missing or unreadable: keep whatever was read.
        }
        return sorted ? events : events.OrderBy(e => e.At).ToList();
    }

    public void Append(HistoryEvent e)
    {
        var line = JsonSerializer.Serialize(e, Compact) + "\n";
        AsIOException(() =>
        {
            using var stream = new FileStream(_eventsPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
            if (stream.Length > 0)
            {
                stream.Seek(-1, SeekOrigin.End);
                if (stream.ReadByte() != '\n') line = "\n" + line;
            }
            stream.Seek(0, SeekOrigin.End);
            stream.Write(Encoding.UTF8.GetBytes(line));
        });
    }

    public void DeleteHistory() => AsIOException(() => File.Delete(_eventsPath));

    private static JsonSerializerOptions Options(bool indented) => new()
    {
        WriteIndented = indented,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        AllowOutOfOrderMetadataProperties = true,
    };

    private static HistoryEvent? Parse(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        try
        {
            var e = JsonSerializer.Deserialize<HistoryEvent>(line, Compact);
            // Dates near the calendar's limits cannot be converted between time zones.
            if (e is null || e.At.Year is < 2000 or > 2200) return null;
            return e switch
            {
                BreakRecord b when Enum.IsDefined(b.Type) && Enum.IsDefined(b.Outcome) && Enum.IsDefined(b.Source)
                    && b.ElapsedSeconds >= 0 && b.LengthSeconds >= 0 => b,
                SnoozeRecord s when Enum.IsDefined(s.Type) => s,
                ActiveRecord a when a.Seconds >= 0 => a,
                _ => null,
            };
        }
        catch (Exception ex) when (IsContentError(ex))
        {
            return null;
        }
    }

    /// <summary>Null when missing, unreadable or damaged; only a damaged file is renamed aside.</summary>
    private static T? LoadDocument<T>(string path, string[] required, Func<T, bool> isValid) where T : class
    {
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            return null;
        }

        try
        {
            // Absent objects would silently take their initializer values, so look for them first.
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && required.All(name => root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Object)
                && root.Deserialize<T>(Indented) is { } value
                && isValid(value))
            {
                return value;
            }
        }
        catch (Exception ex) when (IsContentError(ex))
        {
        }

        SetAside(path);
        return null;
    }

    private static bool IsValid(EngineState state) =>
        state.ActiveSeconds.All(p => Enum.IsDefined(p.Key) && p.Value is >= 0 and <= MaxCounterSeconds)
        && state.Pauses.All(p => Enum.IsDefined(p.Key) && p.Value is not null);

    private static void SetAside(string path)
    {
        var name = $"{path}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}";
        try
        {
            var target = name;
            for (var i = 2; File.Exists(target); i++) target = $"{name}-{i}";
            File.Move(path, target);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            // Cannot rename now; the next save replaces it.
        }
    }

    private static void Replace<T>(string path, T value)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, Indented);
        var temp = path + ".tmp";
        AsIOException(() =>
        {
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        });
    }

    /// <summary>The interface promises IOException only, but Windows also reports access denied.</summary>
    private static void AsIOException(Action write)
    {
        try
        {
            write();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
        {
            throw new IOException(ex.Message, ex);
        }
    }

    private static bool IsFileError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or SecurityException;

    private static bool IsContentError(Exception ex) =>
        ex is JsonException or NotSupportedException or ArgumentException or InvalidOperationException or FormatException;
}
