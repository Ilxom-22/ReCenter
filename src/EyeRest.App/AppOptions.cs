using System.Globalization;
using System.IO;

namespace EyeRest.App;

public sealed record AppOptions(string DataDirectory, bool IsDefaultDirectory, double Speed, bool Minimized)
{
    public static AppOptions Parse(string[] args)
    {
        string? dir = null;
        double speed = 1;
        bool minimized = false;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--data-dir" when i + 1 < args.Length: dir = Path.GetFullPath(args[++i]); break;
                case "--speed" when i + 1 < args.Length:
                    if (double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s is >= 1 and <= 1000)
                        speed = s;
                    break;
                case "--minimized": minimized = true; break;
            }
        }
        var standard = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EyeRest");
        // Accelerated time must never end up in real history.
        if (dir is null && speed != 1) dir = Path.Combine(Path.GetTempPath(), "EyeRest-speed-test");
        return new AppOptions(dir ?? standard, dir is null, speed, minimized);
    }
}
