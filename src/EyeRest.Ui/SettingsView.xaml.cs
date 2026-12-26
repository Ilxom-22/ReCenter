using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Threading;
using EyeRest.Contracts;

namespace EyeRest.Ui;

public partial class SettingsView : UserControl
{
    private IAppController _controller = null!;
    private AppSettings? _loaded;
    private bool _loading;
    private ChosenApps _apps = [];
    private readonly DispatcherTimer _toastTimer = new();

    public SettingsView()
    {
        InitializeComponent();
        _toastTimer.Tick += (_, _) => HideToast();
        SizeChanged += (_, e) => SmartSwitches.Columns = Switches.Columns = e.NewSize.Width >= 1000 ? 3 : 1;
        Eye.Configure("Eye break", "Look at something 20 ft (6 m) away.",
            new Field([20, 30, 45, 60], "min", 60, Minutes(1, 120)), new Field([20, 30, 50, 60], "s", 1, "10 to 300"));
        Move.Configure("Move break", "Stand, stretch or walk.",
            new Field([30, 45, 60, 90], "min", 60, Minutes(10, 240)), new Field([3, 5, 10], "min", 60, "1 to 30"));
        Long.Configure("Long break", "Leave the computer.",
            new Field([120, 150, 180], "min", 60, Minutes(30, 480)), new Field([10, 15, 20], "min", 60, Minutes(5, 60)));
        foreach (var editor in new[] { Eye, Move, Long }) editor.Edited += OnEdited;
        foreach (var theme in Enum.GetValues<ColorTheme>()) AddChoice(Themes, theme, theme.ToString(), $"{theme} colours");
        foreach (var shortcut in Enum.GetValues<BreakShortcut>())
            AddChoice(Shortcuts, shortcut, Format.Name(shortcut), $"Shortcut {Format.Name(shortcut)}");
        foreach (var box in new[] { Calls, Recording, FullScreen, Autostart, Lock, Chime, Typing, Media })
        {
            box.Checked += (_, _) => OnEdited();
            box.Unchecked += (_, _) => OnEdited();
        }
    }

    private void AddChoice<T>(Panel panel, T value, string text, string spoken)
    {
        var chip = new RadioButton { Content = text, Tag = null, DataContext = value };
        AutomationProperties.SetName(chip, spoken);
        chip.SetResourceReference(StyleProperty, "Chip");
        chip.Checked += (_, _) => OnEdited();
        panel.Children.Add(chip);
    }

    private static void Choose<T>(Panel panel, T value)
    {
        foreach (RadioButton chip in panel.Children) chip.IsChecked = Equals(chip.DataContext, value);
    }

    private static T Chosen<T>(Panel panel) =>
        (T)panel.Children.Cast<RadioButton>().First(c => c.IsChecked == true).DataContext;

    private static string Minutes(int from, int to) => TimeText.Range(TimeSpan.FromMinutes(from), TimeSpan.FromMinutes(to));

    internal void Attach(IAppController controller)
    {
        _controller = controller;
        Load(controller.Settings);
    }

    /// <summary>Picks up outside changes, but never over unsaved edits.</summary>
    internal void Sync()
    {
        if (_controller.Settings != _loaded && !IsDirty()) Load(_controller.Settings);
    }

    private void Load(AppSettings settings)
    {
        _loaded = settings;
        Fill(settings);
        UpdateButtons();
    }

    private void Fill(AppSettings settings)
    {
        _loading = true;
        Eye.Fill(settings.Eye);
        Move.Fill(settings.Move);
        Long.Fill(settings.Long);
        Autostart.IsChecked = settings.StartWithWindows;
        Lock.IsChecked = settings.LockCountsAsBreak;
        Chime.IsChecked = settings.ChimeEnabled;
        Typing.IsChecked = settings.WaitWhileTyping;
        Media.IsChecked = settings.PauseMedia;
        Choose(Themes, settings.Theme);
        Choose(Shortcuts, settings.Shortcut);
        Calls.IsChecked = settings.HoldDuringCalls;
        Recording.IsChecked = settings.HoldDuringRecording;
        FullScreen.IsChecked = settings.HoldInFullScreen;
        ShowApps(settings.HoldForApps);
        ClosePicker();
        _loading = false;
    }

    /// <summary>null when some text is not a number; errors then says which.</summary>
    private AppSettings? Read(List<string> errors)
    {
        var eye = Eye.Read(errors);
        var move = Move.Read(errors);
        var @long = Long.Read(errors);
        if (eye is null || move is null || @long is null) return null;
        return new AppSettings
        {
            Eye = eye,
            Move = move,
            Long = @long,
            StartWithWindows = Autostart.IsChecked == true,
            LockCountsAsBreak = Lock.IsChecked == true,
            ChimeEnabled = Chime.IsChecked == true,
            WaitWhileTyping = Typing.IsChecked == true,
            PauseMedia = Media.IsChecked == true,
            Theme = Chosen<ColorTheme>(Themes),
            Shortcut = Chosen<BreakShortcut>(Shortcuts),
            HoldDuringCalls = Calls.IsChecked == true,
            HoldDuringRecording = Recording.IsChecked == true,
            HoldInFullScreen = FullScreen.IsChecked == true,
            HoldForApps = _apps,
        };
    }

    private void ShowApps(ChosenApps apps)
    {
        _apps = apps;
        AppsNote.Text = apps.Count == 0 ? "None yet. Breaks wait while an app you add here is in front." : "Breaks wait while one of these is in front.";
        Apps.Children.Clear();
        foreach (var app in apps) Apps.Children.Add(AppButton(app.Name + "  \u00D7", "Remove " + app.Name, () => RemoveApp(app)));
    }

    private static Button AppButton(string text, string spoken, Action click)
    {
        // Text blocks, because a button reads "_" in a name as a shortcut key.
        var button = new Button { Content = new TextBlock { Text = text } };
        AutomationProperties.SetName(button, spoken);
        button.Click += (_, _) => click();
        return button;
    }

    // A new list each time: the old one may be the saved settings.
    private void Add(ChosenApp app)
    {
        if (!_apps.Any(a => a.Is(app.Process))) ShowApps([.. _apps, app]);
        ListOpenApps();
        OnEdited();
    }

    private void RemoveApp(ChosenApp app)
    {
        ShowApps([.. _apps.Where(a => a != app)]);
        if (AppPicker.IsVisible) ListOpenApps();
        OnEdited();
        (AddApp.IsVisible ? AddApp : PickerDone).Focus();
    }

    private void ListOpenApps()
    {
        OpenApps.Children.Clear();
        foreach (var app in _controller.OpenApps().Where(o => !_apps.Any(a => a.Is(o.Process))))
            OpenApps.Children.Add(AppButton(app.Name, "Add " + app.Name, () => { Add(app); PickerDone.Focus(); }));
        PickerNote.Text = OpenApps.Children.Count == 0 ? "No other apps are open. Open the app and come back, or choose its program file."
            : "Choose from the apps that are open now. To see another one here, open it first.";
    }

    private void OnAddApp(object sender, RoutedEventArgs e)
    {
        ListOpenApps();
        AddApp.Visibility = Visibility.Collapsed;
        AppPicker.Visibility = Visibility.Visible;
        AppPicker.UpdateLayout();
        AppPicker.BringIntoView();
        PickerDone.Focus();
    }

    private void OnPickerDone(object sender, RoutedEventArgs e)
    {
        ClosePicker();
        AddApp.Focus();
    }

    private void ClosePicker()
    {
        AppPicker.Visibility = Visibility.Collapsed;
        AddApp.Visibility = Visibility.Visible;
    }

    private void OnBrowseApp(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose an app",
            Filter = "Apps (*.exe;*.lnk)|*.exe;*.lnk",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        if (!dialog.FileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            Say("That is not a program file. Open the app and choose it from the list instead.", true);
            return;
        }
        Add(ChosenApp.FromFile(dialog.FileName));
    }

    private bool IsDirty() => Read([]) != _loaded;

    private void OnEdited()
    {
        if (_loading || _loaded is null) return;
        Say("", false);
        HideToast();
        UpdateButtons();
    }

    private void UpdateButtons() => SaveButton.IsEnabled = CancelButton.IsEnabled = IsDirty();

    private void Say(string message, bool error)
    {
        if (Status.Text == message) return;
        Status.Text = message;
        Status.SetResourceReference(TextBlock.ForegroundProperty, error ? "Error" : "Muted");
        if (message.Length > 0)
            UIElementAutomationPeer.CreatePeerForElement(Status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var errors = new List<string>();
        var settings = Read(errors);
        if (settings is not null) errors.AddRange(_controller.ApplySettings(settings));
        if (errors.Count > 0)
        {
            // The bar keeps the reason in view after the toast has gone.
            var reason = string.Join(Environment.NewLine, errors);
            Say(reason, true);
            ShowToast($"Settings were not saved.{Environment.NewLine}{reason}", true);
            return;
        }

        FocusAway();
        Load(_controller.Settings);
        Say("", false);
        ShowToast("Settings saved.", false);
    }

    private void ShowToast(string message, bool error)
    {
        ToastText.Text = message;
        var color = error ? "Error" : "Good";
        ToastIcon.SetResourceReference(Path.DataProperty, error ? "IconFailed" : "IconDone");
        ToastIcon.SetResourceReference(Shape.StrokeProperty, color);
        Toast.SetResourceReference(Border.BorderBrushProperty, color);
        Toast.Visibility = Visibility.Visible;
        UIElementAutomationPeer.CreatePeerForElement(ToastText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromSeconds(error ? 10 : 4);
        _toastTimer.Start();
    }

    private void HideToast()
    {
        _toastTimer.Stop();
        if (ToastClose.IsKeyboardFocused) Scroller.Focus();
        Toast.Visibility = Visibility.Collapsed;
    }

    private void OnToastClose(object sender, RoutedEventArgs e) => HideToast();

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        FocusAway();
        Load(_controller.Settings);
        Say("", false);
        HideToast();
    }

    // The buttons are about to be disabled; keep keyboard focus on the page.
    private void FocusAway()
    {
        if (SaveButton.IsKeyboardFocused || CancelButton.IsKeyboardFocused) Scroller.Focus();
    }

    private void OnDefaults(object sender, RoutedEventArgs e)
    {
        Fill(new AppSettings());
        UpdateButtons();
        Say(IsDirty() ? "Defaults filled in. Save to apply them." : "Already using the defaults.", false);
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        DataNote.Visibility = Visibility.Collapsed;
        ConfirmDelete.Visibility = Visibility.Visible;
        ConfirmDelete.UpdateLayout();
        ConfirmDelete.BringIntoView();
        KeepButton.Focus();
    }

    private void OnKeep(object sender, RoutedEventArgs e)
    {
        ConfirmDelete.Visibility = Visibility.Collapsed;
        DeleteButton.Focus();
    }

    private void OnConfirmDelete(object sender, RoutedEventArgs e)
    {
        var deleted = _controller.DeleteHistory();
        OnKeep(sender, e);
        DataNote.Text = deleted ? "History deleted." : "The history could not be deleted. Close other programs using it and try again.";
        DataNote.Visibility = Visibility.Visible;
    }
}
