using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using EyeRest.Data;
using EyeRest.Platform;
using EyeRest.Ui;
using Microsoft.Win32;

namespace EyeRest.App;

public partial class App : System.Windows.Application
{
    private SingleInstance? _instance;
    private AppController? _controller;
    private AwayMonitor? _away;
    private BreakOverlay? _overlay;
    private TrayIcon? _tray;
    private InputMonitor? _input;
    private Hotkey? _shortcut;
    private MainWindow? _window;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // A static UI gains nothing from the GPU, and its driver costs far more memory than the app itself.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        var options = AppOptions.Parse(e.Args);

        _instance = new SingleInstance(options.DataDirectory);
        if (!_instance.IsFirst)
        {
            _instance.SignalFirst();
            Shutdown();
            return;
        }

        var log = new ErrorLog(options.DataDirectory);
        DispatcherUnhandledException += (_, args) =>
        {
            log.Write(args.Exception);
            _overlay?.Close(); // never leave the screen covered after a fault
            _controller?.AbandonBreak();
            args.Handled = _controller is not null;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) log.Write(ex);
        };

        _overlay = new BreakOverlay();
        _away = new AwayMonitor(options.Speed);
        _input = new InputMonitor();
        _shortcut = new Hotkey();
        _controller = new AppController(new AppStore(options.DataDirectory), new StatsCalculator(), _overlay, _away, new BusyMonitor(),
            _input, new MediaPlayers(), _shortcut,
            options.IsDefaultDirectory ? new Autostart() : null, new Chime(), new AppClock(options.Speed), log, options.Speed);
        _controller.QuitRequested += Quit;

        _window = new MainWindow(_controller);
        _tray = new TrayIcon();
        _tray.OpenRequested += OpenWindow;
        _tray.Start(_controller);
        _instance.OnSignal(() => Dispatcher.BeginInvoke(OpenWindow));
        SystemEvents.TimeChanged += OnTimeChanged;

        _controller.Start();
        if (!options.Minimized) OpenWindow();
    }

    private void OpenWindow()
    {
        if (_window is null) return;
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private static void OnTimeChanged(object? sender, EventArgs e) => TimeZoneInfo.ClearCachedData();

    private void Quit()
    {
        if (_window is not null) { _window.AllowClose = true; _window.Close(); }
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.TimeChanged -= OnTimeChanged;
        _controller?.SaveState();
        _overlay?.Close();
        _tray?.Dispose();
        _away?.Dispose();
        _input?.Dispose();
        _shortcut?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
