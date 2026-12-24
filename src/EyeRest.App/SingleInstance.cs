using System.Security.Cryptography;
using System.Text;

namespace EyeRest.App;

/// <summary>One instance per data directory. A second launch asks the first to open its window.</summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _open;
    private RegisteredWaitHandle? _wait;

    public bool IsFirst { get; }

    public SingleInstance(string dataDirectory)
    {
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(dataDirectory.ToUpperInvariant())))[..16];
        _open = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\EyeRest-open-{id}");
        _mutex = new Mutex(false, $@"Local\EyeRest-{id}", out var created);
        IsFirst = created;
    }

    public void SignalFirst() => _open.Set();

    public void OnSignal(Action action) =>
        _wait = ThreadPool.RegisterWaitForSingleObject(_open, (_, _) => action(), null, Timeout.Infinite, executeOnlyOnce: false);

    public void Dispose()
    {
        _wait?.Unregister(null);
        _mutex.Dispose();
        _open.Dispose();
    }
}
