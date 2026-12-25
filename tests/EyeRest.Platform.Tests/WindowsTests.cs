using System.Text;
using EyeRest.Platform;
using Microsoft.Win32;

namespace EyeRest.Platform.Tests;

public sealed class AutostartTests : IDisposable
{
    private const string Scratch = @"Software\EyeRestTest";

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(Scratch, throwOnMissingSubKey: false);

    [Fact]
    public void Set_writes_a_quoted_minimized_command_and_removes_it()
    {
        var autostart = new Autostart(Scratch, @"C:\Some Folder\Recenter.exe");
        Assert.False(autostart.IsEnabled);

        autostart.Set(true);
        Assert.True(autostart.IsEnabled);
        using (var key = Registry.CurrentUser.OpenSubKey(Scratch))
            Assert.Equal("\"C:\\Some Folder\\Recenter.exe\" --minimized", key!.GetValue("Recenter"));
        Assert.False(new Autostart(Scratch, @"C:\Elsewhere\Recenter.exe").IsEnabled);

        autostart.Set(false);
        autostart.Set(false);
        Assert.False(autostart.IsEnabled);
    }

    [Fact]
    public void Entry_from_before_the_rename_is_removed()
    {
        using (var key = Registry.CurrentUser.CreateSubKey(Scratch)) key.SetValue("EyeRest", "old");
        new Autostart(Scratch, @"C:\New\Recenter.exe").Set(true);
        using var after = Registry.CurrentUser.OpenSubKey(Scratch);
        Assert.Equal(["Recenter"], after!.GetValueNames());
    }
}

public class ChimeTests
{
    [Fact]
    public void Wave_is_a_short_quiet_pcm_file()
    {
        var wave = Chime.Wave();
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wave, 0, 4));
        Assert.Equal(wave.Length - 8, BitConverter.ToInt32(wave, 4));
        Assert.Equal(wave.Length - 44, BitConverter.ToInt32(wave, 40));
        var peak = Enumerable.Range(0, (wave.Length - 44) / 2).Max(i => Math.Abs((int)BitConverter.ToInt16(wave, 44 + i * 2)));
        Assert.InRange(peak, 1000, short.MaxValue / 3);
        Assert.True((wave.Length - 44) / 2 / 22050.0 < 1);
    }
}
