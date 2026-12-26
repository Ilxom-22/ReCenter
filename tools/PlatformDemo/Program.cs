// Manual check of the break screen. Every mode ends by itself; a watchdog kills it after 10 s.
//   PlatformDemo overlay <outDir>    6 s eye break with screenshot, tray icon and chime
//   PlatformDemo failsafe <outDir>   UI thread blocked past the failsafe
//   PlatformDemo icon <outDir>       writes the tray icon only (no overlay)
//   PlatformDemo ico <outDir>        writes Recenter.ico, the exe icon (no overlay)
//   PlatformDemo session             prints what the session query reports (no overlay)
//   PlatformDemo away                5 s of AwayMonitor heartbeats (no overlay)
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Threading;
using EyeRest.Contracts;
using EyeRest.Platform;

internal static class Program
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Point32 { public int X, Y; }

    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point32 point);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    [STAThread]
    private static int Main(string[] args)
    {
        var mode = args.Length > 0 ? args[0] : "";
        if (mode == "session")
        {
            Console.WriteLine(SessionQuery.Read());
            return 0;
        }
        if (mode == "probe")
        {
            // Separate process: hit-testing from here cannot be stalled by the demo's blocked thread.
            SetProcessDpiAwarenessContext(-4);
            var hit = WindowFromPoint(new Point32 { X = int.Parse(args[1]), Y = int.Parse(args[2]) });
            GetWindowThreadProcessId(hit, out var pid);
            Console.WriteLine(pid);
            return 0;
        }

        new Thread(() => { Thread.Sleep(9500); Console.WriteLine("watchdog exit"); Environment.Exit(3); })
            { IsBackground = true }.Start();
        var outDir = args.Length > 1 ? args[1] : ".";

        if (mode == "ico")
        {
            int[] sizes = [16, 20, 24, 32, 48, 64, 256];
            var images = sizes.Select(size =>
            {
                using var bitmap = EyeIcon.Draw(size);
                using var stream = new MemoryStream();
                bitmap.Save(stream, ImageFormat.Png);
                return stream.ToArray();
            }).ToArray();
            using var writer = new BinaryWriter(File.Create(Path.Combine(outDir, "Recenter.ico")));
            writer.Write((short)0); writer.Write((short)1); writer.Write((short)sizes.Length);
            var offset = 6 + 16 * sizes.Length;
            for (var i = 0; i < sizes.Length; i++)
            {
                writer.Write((byte)sizes[i]); writer.Write((byte)sizes[i]); // 256 is stored as 0
                writer.Write((short)0); writer.Write((short)1); writer.Write((short)32);
                writer.Write(images[i].Length); writer.Write(offset);
                offset += images[i].Length;
            }
            foreach (var image in images) writer.Write(image);
            return 0;
        }

        if (mode == "icon")
        {
            using var sheet = new Bitmap(200, 80);
            using (var g = Graphics.FromImage(sheet))
            {
                g.FillRectangle(new SolidBrush(Color.FromArgb(32, 32, 32)), 0, 0, 100, 80);
                g.FillRectangle(new SolidBrush(Color.FromArgb(243, 243, 243)), 100, 0, 100, 80);
                foreach (var x in new[] { 10, 110 })
                {
                    using var small = EyeIcon.Draw(16);
                    using var big = EyeIcon.Draw(32);
                    g.DrawImageUnscaled(small, x, 30);
                    g.DrawImageUnscaled(big, x + 30, 22);
                }
            }
            sheet.Save(Path.Combine(outDir, "icon.png"), ImageFormat.Png);
            return 0;
        }

        if (mode is not ("overlay" or "failsafe" or "away"))
        {
            Console.WriteLine("usage: PlatformDemo overlay|failsafe|icon|away <outDir>");
            return 1;
        }

        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
        app.Startup += (_, _) =>
        {
            if (mode == "overlay") Overlay(app, outDir);
            else if (mode == "failsafe") Failsafe(app, outDir);
            else Away(app);
        };
        app.Run();
        return 0;
    }

    private static ActiveBreak Break(double elapsed, double length) =>
        new(BreakType.Eye, BreakSource.Manual, TimeSpan.FromSeconds(elapsed), TimeSpan.FromSeconds(length));

    private static void After(double seconds, Action action)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        timer.Tick += (_, _) => { timer.Stop(); action(); };
        timer.Start();
    }

    private static void Report(BreakOverlay overlay, string label)
    {
        var foreground = Native.GetForegroundWindow();
        Console.WriteLine($"[{label}] windows={overlay.Windows.Count} hook={overlay.KeyboardBlocked} " +
            $"foregroundIsPrimary={overlay.Windows.Count > 0 && overlay.Windows[0].Handle == foreground}");
    }

    private static void Shot(Native.Rect r, string path)
    {
        using var bitmap = new Bitmap(r.Right - r.Left, r.Bottom - r.Top);
        using (var g = Graphics.FromImage(bitmap)) g.CopyFromScreen(r.Left, r.Top, 0, 0, bitmap.Size);
        bitmap.Save(path, ImageFormat.Png);
    }

    private static void Overlay(System.Windows.Application app, string outDir)
    {
        var overlay = new BreakOverlay();
        var skips = 0;
        overlay.SkipRequested += () => skips++;

        overlay.Close(); // close when not shown
        overlay.Show(Break(20, 50), TimeSpan.FromSeconds(6), new BreakLook(ColorTheme.Violet, null));
        overlay.Show(Break(20, 50), TimeSpan.FromSeconds(6), new BreakLook(ColorTheme.Violet, null)); // show twice
        Console.WriteLine($"mainWindowAdopted={app.MainWindow is not null}");

        var tray = new TrayIcon();
        tray.Start(new FakeController());
        new Chime().Play();

        var primary = overlay.Windows[0];
        foreach (var monitor in Monitors.All()) Console.WriteLine($"monitor {monitor.Left},{monitor.Top},{monitor.Right},{monitor.Bottom}");
        Native.GetWindowRect(primary.Handle, out var rect);
        Console.WriteLine($"primary window {rect.Left},{rect.Top},{rect.Right},{rect.Bottom}");
        Console.WriteLine($"toolWindow={((long)Native.GetWindowLongPtr(primary.Handle, Native.GwlExStyle) & Native.WsExToolWindow) != 0}");

        // UI Automation invoke stands in for a click: ignored in the first second, honoured after it.
        void InvokeSkip()
        {
            var button = (System.Windows.Controls.Button)primary.FindName("SkipButton");
            ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
        }
        After(0.2, InvokeSkip);
        After(0.5, () => Console.WriteLine($"skips during grace={skips}"));
        After(1.2, () =>
        {
            Report(overlay, "1.2s");
            Console.WriteLine($"focusedElement={System.Windows.Input.Keyboard.FocusedElement?.GetType().Name}");
            Shot(rect, Path.Combine(outDir, "overlay.png"));
            primary.Close(); // what Alt+F4 does
            Console.WriteLine($"survivedClose={primary.IsVisible}");
        });
        After(2, () => { overlay.Update(Break(30, 50)); InvokeSkip(); });
        After(2.5, () => { Console.WriteLine($"skips after grace={skips}"); Shot(rect, Path.Combine(outDir, "overlay-partial.png")); });
        After(3.5, () =>
        {
            overlay.Close();
            overlay.Close();
            Report(overlay, "closed");
            tray.Dispose();
            app.Shutdown();
        });
    }

    private static void Failsafe(System.Windows.Application app, string outDir)
    {
        var overlay = new BreakOverlay();
        var clock = Stopwatch.StartNew();
        overlay.FailsafeTriggered += () =>
        {
            Console.WriteLine($"FailsafeTriggered at {clock.Elapsed.TotalSeconds:0.0}s on UI thread={app.Dispatcher.CheckAccess()}");
            Report(overlay, "after failsafe");
            app.Shutdown();
        };
        overlay.Show(Break(0, 10), TimeSpan.Zero, new BreakLook(ColorTheme.Violet, null)); // failsafe at 5 s
        var handle = overlay.Windows[0].Handle;
        Native.GetWindowRect(handle, out var rect);
        var x = (rect.Left + rect.Right) / 2;
        var y = rect.Top + 40;

        new Thread(() =>
        {
            foreach (var at in new[] { 2.0, 6.5 })
            {
                Thread.Sleep(TimeSpan.FromSeconds(Math.Max(0, at - clock.Elapsed.TotalSeconds)));
                DwmGetWindowAttribute(handle, 14 /* DWMWA_CLOAKED */, out var cloaked, sizeof(int));
                using var pixel = new Bitmap(1, 1);
                using (var g = Graphics.FromImage(pixel)) g.CopyFromScreen(x, y, 0, 0, pixel.Size);
                var c = pixel.GetPixel(0, 0);
                var probe = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"probe {x} {y}")
                    { RedirectStandardOutput = true, UseShellExecute = false })!;
                var owner = probe.StandardOutput.ReadToEnd().Trim();
                Console.WriteLine($"[blocked, t={clock.Elapsed.TotalSeconds:0.0}s] cloaked={cloaked} " +
                    $"pixel={c.R:X2}{c.G:X2}{c.B:X2} windowUnderPointIsOurs={owner == Environment.ProcessId.ToString()} " +
                    $"hook={overlay.KeyboardBlocked}");
            }
        }) { IsBackground = true }.Start();

        After(1, () => { Console.WriteLine("blocking UI thread"); Thread.Sleep(6000); Console.WriteLine("UI thread free"); });
    }

    private static void Away(System.Windows.Application app)
    {
        var monitor = new AwayMonitor(speed: 10);
        var total = TimeSpan.Zero;
        var beats = 0;
        monitor.Heartbeat += delta => { total += delta; beats++; };
        monitor.Returned += away => Console.WriteLine($"Returned {away}");
        monitor.Start();
        After(5.5, () =>
        {
            Console.WriteLine($"beats={beats} reported={total.TotalSeconds:0.0}s (speed 10) away={monitor.IsAway}");
            monitor.LockCountsAsAway = false;
            monitor.Dispose();
            app.Shutdown();
        });
    }

    private sealed class FakeController : IAppController
    {
        public IReadOnlyList<ChosenApp> OpenApps() => [];
        public AppSettings Settings { get; } = new();
        public EngineSnapshot Snapshot { get; } = new(
            [new(BreakType.Eye, true, null, TimeSpan.FromMinutes(12))],
            BreakType.Eye, TimeSpan.FromMinutes(12), null, null, null);
        public DashboardStats Stats => throw new NotSupportedException();
        public BusyStatus? Busy => null;
        public RangeStats GetRange(StatsRange range) => throw new NotSupportedException();
        public event Action? Changed { add { } remove { } }
        public void StartBreak(BreakType type) { }
        public void Pause(BreakType? type, PauseKind kind) { }
        public void Resume(BreakType? type) { }
        public IReadOnlyList<string> ApplySettings(AppSettings settings) => [];
        public bool DeleteHistory() => true;
        public void Quit() { }
    }
}
