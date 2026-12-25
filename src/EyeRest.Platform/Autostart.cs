using System.IO;
using System.Security;
using EyeRest.Contracts;
using Microsoft.Win32;

namespace EyeRest.Platform;

/// <summary>Per-user Run entry that starts the app minimized at sign-in.</summary>
public sealed class Autostart : IAutostart
{
    private const string ValueName = "Recenter";
    private const string OldName = "EyeRest"; // until 1.3
    private readonly string _subKey;
    private readonly string _command;

    public Autostart(string subKey = @"Software\Microsoft\Windows\CurrentVersion\Run", string? exePath = null)
    {
        _subKey = subKey;
        _command = $"\"{exePath ?? Environment.ProcessPath}\" --minimized";
        Delete(OldName); // it would start a file that is gone
    }

    public bool IsEnabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(_subKey);
                return string.Equals(key?.GetValue(ValueName) as string, _command, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
            {
                return false;
            }
        }
    }

    /// <summary>A registry that policy has locked is left alone; IsEnabled then reports the truth.</summary>
    public void Set(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(_subKey);
            if (enabled) key.SetValue(ValueName, _command);
            else key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
        }
    }

    private void Delete(string name)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(_subKey, writable: true);
            key?.DeleteValue(name, throwOnMissingValue: false);
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
        }
    }
}
