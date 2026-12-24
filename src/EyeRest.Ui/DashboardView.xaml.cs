using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using EyeRest.Contracts;

namespace EyeRest.Ui;

public partial class DashboardView : UserControl
{
    private static readonly BreakType[] Types = [BreakType.Eye, BreakType.Move, BreakType.Long];

    private readonly (TextBlock Name, TextBlock Value)[] _columns;
    private readonly (DockPanel Row, TextBlock Text, Button Resume)[] _paused;
    private readonly TextBlock[] _attention = new TextBlock[3];
    private readonly Dictionary<string, TextBlock> _today = new();
    private readonly DayBar[] _days = new DayBar[7];
    private IAppController _controller = null!;
    private BreakType? _pauseScope;

    public DashboardView()
    {
        InitializeComponent();
        _columns = Types.Select(_ => AddColumn()).ToArray();
        _paused = Enumerable.Range(0, 4).Select(i => AddPausedRow(i == 0 ? null : Types[i - 1])).ToArray();
        for (var i = 0; i < _attention.Length; i++)
            AttentionList.Children.Add(_attention[i] = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
        foreach (var label in new[] { "Screen time", "Breaks taken", "Longest unbroken screen time", "Eye breaks", "Move breaks", "Long breaks", "Screen time since standing", "Skipped", "Snoozed" })
            AddStat(label);
        for (var i = 0; i < _days.Length; i++) Chart.Children.Add(_days[i] = new DayBar());
        GoalLine.Margin = new Thickness(0, DayBar.GoalTop, 0, 0);
        GoalLabel.Margin = new Thickness(0, DayBar.GoalTop - 8, 0, 0);
        BuildPauseChoices();
    }

    internal void Attach(IAppController controller)
    {
        _controller = controller;
        StartEye.Click += (_, _) => _controller.StartBreak(BreakType.Eye);
        StartMove.Click += (_, _) => _controller.StartBreak(BreakType.Move);
        StartLong.Click += (_, _) => _controller.StartBreak(BreakType.Long);
    }

    internal void Update()
    {
        var snapshot = _controller.Snapshot;
        UpdateNext(snapshot);
        UpdatePause(snapshot);
        StartEye.IsEnabled = StartMove.IsEnabled = StartLong.IsEnabled = snapshot.Current is null;
        UpdateStats(_controller.Stats);
    }

    private void UpdateNext(EngineSnapshot s)
    {
        var enabled = s.Types.Where(t => t.Enabled).ToList();
        string label, time, note = "";
        if (s.Current is { } current)
        {
            label = $"{Format.Name(current.Type)} break in progress";
            time = TimeText.Countdown(current.Remaining);
        }
        else if (s.SnoozedType is { } snoozed && s.SnoozeRemaining is { } remaining)
        {
            label = $"{Format.Name(snoozed)} break snoozed, back in";
            time = TimeText.Countdown(remaining);
        }
        else if (s is { NextType: { } next, NextIn: { } nextIn })
        {
            label = $"Next: {Format.Name(next).ToLowerInvariant()} break in";
            time = TimeText.Countdown(nextIn);
        }
        else if (enabled.Count == 0)
        {
            label = "No breaks scheduled";
            time = "Off";
            note = "Every break type is turned off. Turn one on in Settings.";
        }
        else if (enabled.All(t => t.Pause is not null))
        {
            label = "Breaks are paused";
            time = "Paused";
            note = "Counting continues where it stopped when you resume.";
        }
        else
        {
            label = "Next break";
            time = "--:--";
        }

        HeroLabel.Text = label;
        HeroTime.Text = time;
        HeroNote.Text = note;
        HeroNote.Visibility = Show(note.Length > 0);

        for (var i = 0; i < Types.Length; i++)
        {
            var status = s.Types[i];
            var value = !status.Enabled ? "Off"
                : status.Pause is not null ? "Paused"
                : status.Remaining is { } left ? (left > TimeSpan.Zero ? TimeText.Countdown(left) : "Due")
                : "--:--";
            _columns[i].Value.Text = value;
        }
    }

    private void UpdatePause(EngineSnapshot s)
    {
        var relevant = s.Types.Where(t => t.Enabled).ToList();
        if (relevant.Count == 0) relevant = s.Types.ToList();
        var allPaused = relevant.All(t => t.Pause is not null);
        var together = allPaused && relevant.Select(t => t.Pause!.Until).Distinct().Count() == 1;

        SetPausedRow(0, together ? $"Paused {Format.Paused(relevant[0].Pause!)}" : null);
        for (var i = 0; i < Types.Length; i++)
        {
            var status = relevant.FirstOrDefault(t => t.Type == Types[i]);
            SetPausedRow(i + 1, !together && status?.Pause is { } pause
                ? $"{Format.Name(Types[i])} breaks paused {Format.Paused(pause)}" : null);
        }

        if (allPaused)
        {
            if (PauseButton.IsKeyboardFocused || PausePanel.IsKeyboardFocusWithin) StartEye.Focus();
            PausePanel.Visibility = Visibility.Collapsed;
        }
        PauseButton.Visibility = Show(!allPaused);
    }

    private void SetPausedRow(int index, string? text)
    {
        var (row, label, resume) = _paused[index];
        if (text is null && resume.IsKeyboardFocused) StartEye.Focus();
        row.Visibility = Show(text is not null);
        if (text is null) return;
        label.Text = text;
    }

    private void UpdateStats(DashboardStats stats)
    {
        AttentionSection.Visibility = Show(stats.Attention.Count > 0);
        for (var i = 0; i < _attention.Length; i++)
        {
            var has = i < stats.Attention.Count;
            _attention[i].Visibility = Show(has);
            if (has) _attention[i].Text = stats.Attention[i];
        }

        var hasHistory = stats.Offered > 0 || stats.Last7Days.Any(d => d.TakenPercent is not null);
        FirstRun.Visibility = Show(!hasHistory && stats.Snoozed == 0);

        _today["Screen time"].Text = TimeText.Duration(stats.ScreenTime);
        _today["Breaks taken"].Text = Counts(stats.Taken, stats.Offered);
        _today["Longest unbroken screen time"].Text = TimeText.Duration(stats.LongestStretch);
        SetType("Eye breaks", stats.Eye);
        SetType("Move breaks", stats.Move);
        SetType("Long breaks", stats.Long);
        _today["Screen time since standing"].Text = stats.SinceStoodUp is { } since ? TimeText.Duration(since) : "No record";
        _today["Skipped"].Text = stats.Skipped.ToString(CultureInfo.CurrentCulture);
        _today["Snoozed"].Text = stats.Snoozed.ToString(CultureInfo.CurrentCulture);

        for (var i = 0; i < _days.Length && i < stats.Last7Days.Count; i++)
            _days[i].Set(stats.Last7Days[i], i == stats.Last7Days.Count - 1);

        var streak = stats.StreakDays == 1 ? "1 day" : $"{stats.StreakDays} days";
        Summary.Text = stats.Last7Days.All(d => d.ScreenTime == TimeSpan.Zero && d.TakenPercent is null)
            ? "No history for the last 7 days yet."
            : $"Average screen time {TimeText.Duration(stats.AverageDailyScreenTime)} a day.   Streak at 70% or more: {streak}.";
    }

    private void SetType(string key, TypeCounts counts)
    {
        var text = _today[key];
        text.Text = Counts(counts.Taken, counts.Offered);
        var detail = $"{counts.Full} full, {counts.Partial} partial, {counts.Skipped} skipped";
        var tile = (FrameworkElement)text.Parent;
        if (!Equals(tile.ToolTip, detail))
        {
            tile.ToolTip = detail;
            AutomationProperties.SetHelpText(text, detail);
        }
    }

    private static string Counts(int taken, int offered) => offered == 0 ? "None yet" : $"{taken} of {offered}";

    private static Visibility Show(bool show) => show ? Visibility.Visible : Visibility.Collapsed;

    private (TextBlock, TextBlock) AddColumn()
    {
        var name = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12 };
        name.SetResourceReference(StyleProperty, "Caption");
        name.Text = Format.Name(Types[TypeColumns.Children.Count]);
        var value = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, FontSize = 20 };
        System.Windows.Documents.Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
        var panel = new StackPanel { Children = { name, value } };
        var cell = new Border { Child = panel, BorderThickness = new Thickness(TypeColumns.Children.Count == 0 ? 0 : 1, 0, 0, 0) };
        cell.SetResourceReference(Border.BorderBrushProperty, "Line");
        TypeColumns.Children.Add(cell);
        return (name, value);
    }

    private (DockPanel, TextBlock, Button) AddPausedRow(BreakType? type)
    {
        var resume = new Button { Content = "Resume", Margin = new Thickness(0) };
        AutomationProperties.SetName(resume, type is { } t ? $"Resume {Format.Name(t).ToLowerInvariant()} breaks" : "Resume all breaks");
        resume.Click += (_, _) => _controller.Resume(type);
        DockPanel.SetDock(resume, Dock.Right);
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed, Children = { resume, text } };
        PausedRows.Children.Add(row);
        return (row, text, resume);
    }

    private void AddStat(string label)
    {
        var caption = new TextBlock { Text = label, FontSize = 12 };
        caption.SetResourceReference(StyleProperty, "Caption");
        var value = new TextBlock { FontSize = 20, TextTrimming = TextTrimming.CharacterEllipsis };
        AutomationProperties.SetName(value, label);
        // A screen reader reads the name in place of the text, so the value goes in the item status.
        var descriptor = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        descriptor.AddValueChanged(value, (_, _) => AutomationProperties.SetName(value, $"{label}: {value.Text}"));
        TodayGrid.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 12, 12), Background = System.Windows.Media.Brushes.Transparent, Children = { caption, value } });
        _today[label] = value;
    }

    private void BuildPauseChoices()
    {
        foreach (var scope in new BreakType?[] { null, BreakType.Eye, BreakType.Move, BreakType.Long })
        {
            var chip = new RadioButton { Content = scope is { } t ? Format.Name(t) : "All breaks", IsChecked = scope is null };
            chip.SetResourceReference(StyleProperty, "Chip");
            chip.Checked += (_, _) => _pauseScope = scope;
            PauseScope.Children.Add(chip);
        }

        TimeSpan half = TimeSpan.FromMinutes(30), one = TimeSpan.FromHours(1), two = TimeSpan.FromHours(2);
        foreach (var (text, spoken, kind) in new[]
        {
            (TimeText.Duration(half), "for 30 min", PauseKind.Minutes30),
            (TimeText.Duration(one), $"for {TimeText.Words(one)}", PauseKind.Hour1),
            (TimeText.Duration(two), $"for {TimeText.Words(two)}", PauseKind.Hours2),
            ("Rest of today", "for the rest of today", PauseKind.RestOfToday),
            ("Until resumed", "until resumed", PauseKind.UntilResumed),
        })
        {
            var button = new Button { Content = text, Margin = new Thickness(0, 0, 6, 6) };
            AutomationProperties.SetName(button, $"Pause {spoken}");
            button.Click += (_, _) =>
            {
                PausePanel.Visibility = Visibility.Collapsed;
                PauseButton.Focus();
                _controller.Pause(_pauseScope, kind);
            };
            PauseDurations.Children.Add(button);
        }
    }

    private void OnPauseButton(object sender, RoutedEventArgs e)
    {
        var open = PausePanel.Visibility != Visibility.Visible;
        PausePanel.Visibility = Show(open);
        if (open) ((RadioButton)PauseScope.Children[0]).IsChecked = true;
    }

    private void OnPauseKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        PausePanel.Visibility = Visibility.Collapsed;
        PauseButton.Focus();
        e.Handled = true;
    }
}
