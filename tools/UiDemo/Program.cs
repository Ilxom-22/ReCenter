using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EyeRest.Ui;

namespace UiDemo;

/// <summary>
/// UiDemo [--state normal|empty|paused|partpaused|snoozed|attention|disabled|settings] [--theme light|dark]
/// [--shot out.png] [--size 760x680] [--scale 1.5] [--scroll end] [--press "Pause breaks"] [--check]
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string? Option(string name)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        if (args.Contains("--check")) return Checks.Run();

        var state = Option("--state") ?? "normal";
        var controller = new FakeController(state);
        var window = new MainWindow(controller);
        if (Option("--theme") is { } theme) window.ForceDarkTheme = theme == "dark";
        if (state == "settings") window.ShowSettings();

        if (Option("--shot") is not { } path)
        {
            window.AllowClose = true;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) => controller.Advance();
            timer.Start();
            window.Closed += (_, _) => app.Shutdown();
            window.Show();
            return app.Run();
        }

        // The content is rendered, so the size is that of the client area.
        var size = (Option("--size") ?? "744x681").Split('x').Select(int.Parse).ToArray();
        window.Width = size[0] + 16;
        window.Height = size[1] + 39;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = window.Top = -20000;
        window.ShowInTaskbar = false;
        window.ShowActivated = false;
        window.Show();
        Pump();

        if (Option("--press") is { } button) Press(window, button);
        if (Option("--scroll") == "end")
            foreach (var viewer in Descendants<ScrollViewer>(window).Where(v => v.IsVisible))
                viewer.ScrollToEnd();
        Pump();

        var root = (FrameworkElement)window.Content;
        var scale = double.Parse(Option("--scale") ?? "1", System.Globalization.CultureInfo.InvariantCulture);
        var bitmap = new RenderTargetBitmap((int)Math.Round(root.ActualWidth * scale), (int)Math.Round(root.ActualHeight * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using (var file = File.Create(path)) encoder.Save(file);
        window.AllowClose = true;
        window.Close();
        return 0;
    }

    internal static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

    internal static void Press(Window window, string name)
    {
        var button = Descendants<Button>(window).First(b => b.IsVisible
            && (System.Windows.Automation.AutomationProperties.GetName(b) == name || Equals(b.Content, name)));
        ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
        Pump();
    }

    internal static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var deeper in Descendants<T>(child)) yield return deeper;
        }
    }
}
