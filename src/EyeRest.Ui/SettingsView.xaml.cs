using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using EyeRest.Contracts;

namespace EyeRest.Ui;

public partial class SettingsView : UserControl
{
    private IAppController _controller = null!;
    private AppSettings? _loaded;
    private bool _loading;

    public SettingsView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => Switches.Columns = e.NewSize.Width >= 1000 ? 3 : 1;
        Eye.Configure("Eye break", "Look at something 20 ft (6 m) away.",
            new Field([20, 30, 45, 60], "min", 60, Minutes(1, 120)), new Field([20, 30, 50, 60], "s", 1, "10 to 300"));
        Move.Configure("Move break", "Stand, stretch or walk.",
            new Field([30, 45, 60, 90], "min", 60, Minutes(10, 240)), new Field([3, 5, 10], "min", 60, "1 to 30"));
        Long.Configure("Long break", "Leave the computer.",
            new Field([120, 150, 180], "min", 60, Minutes(30, 480)), new Field([10, 15, 20], "min", 60, Minutes(5, 60)));
        foreach (var editor in new[] { Eye, Move, Long }) editor.Edited += OnEdited;
        foreach (var box in new[] { Autostart, Lock, Chime })
        {
            box.Checked += (_, _) => OnEdited();
            box.Unchecked += (_, _) => OnEdited();
        }
    }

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
        };
    }

    private bool IsDirty() => Read([]) != _loaded;

    private void OnEdited()
    {
        if (_loading || _loaded is null) return;
        Say("", false);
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
            Say(string.Join(Environment.NewLine, errors), true);
            return;
        }

        FocusAway();
        Load(_controller.Settings);
        Say("Saved.", false);
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        FocusAway();
        Load(_controller.Settings);
        Say("", false);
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
