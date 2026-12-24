using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using EyeRest.Contracts;
using EyeRest.Shared;

namespace EyeRest.Platform;

internal partial class OverlayWindow : Window
{
    private readonly Func<bool> _acceptsInput;
    private bool _closing;

    public OverlayWindow(bool primary, BreakLook look, Func<bool> acceptsInput, Action snooze, Action skip)
    {
        InitializeComponent();
        if (look.Theme != ColorTheme.Violet)
            Resources.MergedDictionaries.Add(ThemeColors.Create(Resources.MergedDictionaries[0], look.Theme));
        if (look.LowPercent is { } low)
        {
            Warning.Visibility = Visibility.Visible;
            WarningText.Text = OverlayText.LowWarning(low);
            SkipButton.MustHold = true;
            SkipButton.FillColor = ((System.Windows.Media.SolidColorBrush)FindResource("ErrorBg")).Color;
        }
        _acceptsInput = acceptsInput;
        if (!primary)
        {
            Heading.Visibility = Guidance.Visibility = Visibility.Collapsed;
            Progress.Visibility = Buttons.Visibility = Warning.Visibility = Visibility.Collapsed;
        }
        SnoozeButton.Click += (_, _) => { if (_acceptsInput()) snooze(); };
        SkipButton.Click += (_, _) => { if (_acceptsInput()) skip(); };
        PreviewKeyDown += (_, e) => e.Handled |= !_acceptsInput();
        PreviewKeyUp += (_, e) => e.Handled |= !_acceptsInput();
        PreviewMouseDown += (_, e) => e.Handled |= !_acceptsInput();

        // The application must not adopt the cover as its main window.
        if (System.Windows.Application.Current is { } app && app.MainWindow == this) app.MainWindow = null;

        Handle = new WindowInteropHelper(this).EnsureHandle();
        var style = (long)Native.GetWindowLongPtr(Handle, Native.GwlExStyle) | Native.WsExToolWindow;
        if (!primary) style |= Native.WsExNoActivate;
        Native.SetWindowLongPtr(Handle, Native.GwlExStyle, (IntPtr)style);
        HwndSource.FromHwnd(Handle)!.AddHook(OnMessage);
    }

    public IntPtr Handle { get; }
    private Native.Rect _bounds;

    public void Place(Native.Rect bounds)
    {
        _bounds = bounds;
        if (Native.GetWindowRect(Handle, out var now) && now.Equals(bounds)) return;
        Native.SetWindowPos(Handle, Native.HwndTopmost, bounds.Left, bounds.Top,
            bounds.Right - bounds.Left, bounds.Bottom - bounds.Top, Native.SwpNoActivate | Native.SwpNoOwnerZOrder);
    }

    public void Render(ActiveBreak current)
    {
        var time = TimeText.BreakCountdown(current.Remaining);
        Heading.Text = OverlayText.Name(current.Type);
        Guidance.Text = OverlayText.Guidance(current.Type);
        Countdown.Text = time;
        AutomationProperties.SetName(Countdown, "Time remaining " + time);
        Progress.Value = OverlayText.Progress(current);
        var skip = OverlayText.Skip(current.SkipCountsAsPartial, SkipButton.MustHold);
        SkipButton.Content = skip;
        AutomationProperties.SetName(SkipButton, skip);
    }

    public void ForceClose()
    {
        _closing = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = !_closing;
        base.OnClosing(e);
    }

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // WPF resizes to Windows' suggestion on a DPI change; put the monitor bounds back afterwards.
        if (msg == Native.WmDpiChanged) Dispatcher.BeginInvoke(() => { if (!_closing) Place(_bounds); });
        return IntPtr.Zero;
    }
}
