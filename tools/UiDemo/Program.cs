using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EyeRest.Ui;

namespace UiDemo;

/// <summary>
/// UiDemo [--state normal|empty|paused|partpaused|snoozed|attention|disabled|held|waiting|low|settings] [--high-contrast]
/// [--shot out.png] [--size 1164x701] [--scale 1.5] [--scroll end] [--theme Ocean] [--range "1 year"] [--eye-length 5] [--press "Pause breaks"] [--check]
/// UiDemo --break eye|move|long [--elapsed 0.6] [--monitor second] --shot out.png [--size 1920x1080] [--low]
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

        EyeRest.Contracts.ColorTheme Theme() => Enum.Parse<EyeRest.Contracts.ColorTheme>(Option("--theme") ?? "Violet", ignoreCase: true);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        if (args.Contains("--check")) return Checks.Run();
        if (Option("--break") is { } kind)
            return BreakShot.Save(Enum.Parse<EyeRest.Contracts.BreakType>(kind, ignoreCase: true),
                double.Parse(Option("--elapsed") ?? "0.3", System.Globalization.CultureInfo.InvariantCulture),
                Option("--monitor") != "second", Option("--size") ?? "1920x1080", Option("--shot")!,
                new EyeRest.Contracts.BreakLook(Theme(), args.Contains("--low") ? 45 : null));

        var state = Option("--state") ?? "normal";
        var controller = new FakeController(state) { Settings = new() { Theme = Theme() } };
        var window = new MainWindow(controller);
        window.ForceHighContrast = args.Contains("--high-contrast");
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
        var size = (Option("--size") ?? "1164x701").Split('x').Select(int.Parse).ToArray();
        window.Width = size[0] + 16;
        window.Height = size[1] + 39;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = window.Top = -20000;
        window.ShowInTaskbar = false;
        window.ShowActivated = false;
        window.Show();
        Pump();

        if (Option("--eye-length") is { } text)
            Descendants<TextBox>(window).First(b => System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("Eye break length")).Text = text;
        if (Option("--range") is { } range)
            Descendants<RadioButton>(window).First(b => Equals(b.Content, range)).IsChecked = true;
        if (Option("--press") is { } button) Press(window, button);
        if (Option("--scroll") == "end")
            foreach (var viewer in Descendants<ScrollViewer>(window).Where(v => v.IsVisible))
                viewer.ScrollToEnd();
        Pump();

        var root = size[1] > 720 ? Detach(window, size[0], size[1]) : (FrameworkElement)window.Content;
        Pump();
        var scale = double.Parse(Option("--scale") ?? "1", System.Globalization.CultureInfo.InvariantCulture);
        var bitmap = new RenderTargetBitmap((int)Math.Round(root.ActualWidth * scale), (int)Math.Round(root.ActualHeight * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(root);
        Write(bitmap, path);
        window.AllowClose = true;
        window.Close();
        return 0;
    }

    // Windows limits a window to about the screen size, so taller shots lay the content out on its own.
    private static FrameworkElement Detach(Window window, int width, int height)
    {
        var content = (UIElement)window.Content;
        window.Content = null;
        var host = new Border { Child = content, Background = window.Background, Resources = window.Resources, UseLayoutRounding = true };
        TextElement.SetForeground(host, window.Foreground);
        TextElement.SetFontFamily(host, window.FontFamily);
        TextElement.SetFontSize(host, window.FontSize);
        TextOptions.SetTextFormattingMode(host, TextOptions.GetTextFormattingMode(window));
        host.Measure(new Size(width, height));
        host.Arrange(new Rect(0, 0, width, height));
        host.UpdateLayout();
        return host;
    }

    internal static void Write(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var file = File.Create(path);
        encoder.Save(file);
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
