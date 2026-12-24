using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using EyeRest.Contracts;

namespace EyeRest.Ui;

public partial class MainWindow : Window
{
    private readonly IAppController _controller;
    private bool? _forceDark;

    public MainWindow(IAppController controller)
    {
        _controller = controller;
        InitializeComponent();
        Height = Math.Max(MinHeight, Math.Min(Height, SystemParameters.WorkArea.Height));
        ApplyTheme();
        Dashboard.Attach(controller);
        SettingsPage.Attach(controller);
        _controller.Changed += Refresh;
        IsVisibleChanged += (_, _) => Refresh();
        StateChanged += (_, _) => Refresh();
    }

    /// <summary>Set by the app when it really wants the window closed; otherwise closing only hides it.</summary>
    public bool AllowClose { get; set; }

    /// <summary>null follows Windows.</summary>
    public bool? ForceDarkTheme
    {
        get => _forceDark;
        set
        {
            _forceDark = value;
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
        const int settingChange = 0x001A, sysColorChange = 0x0015;
        if (message == sysColorChange || (message == settingChange && Marshal.PtrToStringAuto(lParam) == "ImmersiveColorSet"))
            Dispatcher.BeginInvoke(ApplyTheme);
        return IntPtr.Zero;
    }

    private void ApplyTheme() => Theme.Apply(this, _forceDark ?? Theme.SystemIsDark());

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
        if (SettingsPage.Visibility == Visibility.Visible) SettingsPage.Sync();
        else Dashboard.Update();
    }
}
