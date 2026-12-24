using System.IO;

namespace EyeRest.App;

public sealed class ErrorLog(string directory)
{
    private const long MaxBytes = 256 * 1024;
    private readonly string _path = Path.Combine(directory, "errors.log");

    public void Write(Exception e)
    {
        try
        {
            if (File.Exists(_path) && new FileInfo(_path).Length > MaxBytes) File.Delete(_path);
            File.AppendAllText(_path, $"{DateTimeOffset.Now:O} {e}{Environment.NewLine}");
        }
        catch (Exception) { /* Logging must never cause a failure of its own. */ }
    }
}
