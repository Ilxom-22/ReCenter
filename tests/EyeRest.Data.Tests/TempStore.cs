using EyeRest.Data;

namespace EyeRest.Data.Tests;

public abstract class TempStore : IDisposable
{
    protected readonly string Root = Path.Combine(Path.GetTempPath(), "EyeRest.Tests-" + Guid.NewGuid().ToString("N"));
    protected readonly AppStore Store;

    protected TempStore() => Store = new AppStore(Root);

    protected string FilePath(string name) => Path.Combine(Root, name);

    protected string[] SetAside(string name) => Directory.GetFiles(Root, name + ".corrupt-*");

    public void Dispose()
    {
        if (!Directory.Exists(Root)) return;
        foreach (var file in Directory.GetFiles(Root)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(Root, recursive: true);
    }
}
