using System.Text.Json.Nodes;

namespace EyeRest.Core.Tests;

public class ScenarioTests
{
    private static string Folder => Path.Combine(AppContext.BaseDirectory, "scenarios");

    public static TheoryData<string, string> Scenarios()
    {
        var data = new TheoryData<string, string>();
        foreach (var path in Directory.GetFiles(Folder, "*.json").Order())
            foreach (var scenario in Load(Path.GetFileName(path)))
                data.Add(Path.GetFileName(path), (string)scenario!["name"]!);
        return data;
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void AsWritten(string file, string name) => ScenarioRunner.Run(Find(file, name), oneSecondTicks: false);

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void InOneSecondTicks(string file, string name) => ScenarioRunner.Run(Find(file, name), oneSecondTicks: true);

    private static JsonArray Load(string file) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Folder, file)))!["scenarios"]!.AsArray();

    private static JsonObject Find(string file, string name) =>
        Load(file).Single(s => (string)s!["name"]! == name)!.AsObject();
}
