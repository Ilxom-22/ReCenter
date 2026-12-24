using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using EyeRest.Contracts;

namespace EyeRest.Ui;

public partial class MainWindow : Window
{
    private readonly IAppController _controller;
    private bool _forceHighContrast;
    private ColorTheme _theme;

    public MainWindow(IAppController controller)
    {
        _controller = controller;
        InitializeComponent();
        var area = SystemParameters.WorkArea;
        Width = Math.Max(MinWidth, Math.Min(Width, area.Width));
        Height = Math.Max(MinHeight, Math.Min(Height, area.Height));
        ApplyTheme();
        Dashboard.Attach(controller);
        SettingsPage.Attach(controller);
        _controller.Changed += Refresh;
        IsVisibleChanged += (_, _) => Refresh();
        StateChanged += (_, _) => Refresh();
    }

    /// <summary>Set by the app when it really wants the window closed; otherwise closing only hides it.</summary>
    public bool AllowClose { get; set; }

    /// <summary>For the demo tool: shows the high-contrast colours without changing Windows.</summary>
    public bool ForceHighContrast
    {
        get => _forceHighContrast;
        set
        {
            _forceHighContrast = value;
            ApplyTheme();
        }
    }

    public void ShowDashboard() => DashboardTab.IsChecked = true;

    public void ShowSettings() => SettingsTab.IsChecked = true;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyTheme();
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(OnMessage);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (AllowClose) return;
        e.Cancel = true;
        Hide();
    }

    protected override void OnClosed(EventArgs e)
    {
        _controller.Changed -= Refresh;
        base.OnClosed(e);
    }

    private IntPtr OnMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int settingChange = 0x001A, sysColorChange = 0x0015, highContrast = 0x0043;
        if (message == sysColorChange || (message == settingChange && wParam == highContrast))
            Dispatcher.BeginInvoke(ApplyTheme);
        return IntPtr.Zero;
    }

    private void ApplyTheme() => Theme.Apply(this, _forceHighContrast || SystemParameters.HighContrast, _theme = _controller.Settings.Theme);

    private void OnTab(object sender, RoutedEventArgs e)
    {
        if (SettingsPage is null) return; // raised while the XAML is still loading
        var settings = SettingsTab.IsChecked == true;
        SettingsPage.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
        Dashboard.Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
        Refresh();
    }

    private void Refresh()
    {
        if (!IsVisible || WindowState == WindowState.Minimized) return;
        if (_theme != _controller.Settings.Theme) ApplyTheme();
        if (SettingsPage.Visibility == Visibility.Visible) SettingsPage.Sync();
        else Dashboard.Update();
    }
}
