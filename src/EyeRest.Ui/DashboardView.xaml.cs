using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shapes;
using EyeRest.Contracts;

namespace EyeRest.Ui;

public partial class DashboardView : UserControl
{
    private static readonly BreakType[] Types = [BreakType.Eye, BreakType.Move, BreakType.Long];

    private const double WideFrom = 920;

    // In the order they are read out. Places are on a 12-column grid.
    private static readonly string[] StatLabels =
        ["Screen time", "Breaks taken", "Longest unbroken screen time", "Screen time since standing", "Eye breaks", "Move breaks", "Long breaks", "Skipped", "Snoozed"];
    private static readonly (int Row, int Column, int Span)[] WideTiles =
        [(0, 0, 6), (0, 6, 6), (1, 0, 6), (1, 6, 6), (2, 0, 4), (2, 4, 4), (2, 8, 4), (3, 0, 6), (3, 6, 6)];
    private static readonly (int Row, int Column, int Span)[] NarrowTiles =
        [(0, 0, 3), (0, 3, 3), (0, 6, 3), (0, 9, 3), (1, 0, 2), (1, 2, 2), (1, 4, 2), (1, 6, 3), (1, 9, 3)];

    private readonly TextBlock[] _columns;
    private bool? _wide;
    private string? _icon;
    private BreakType? _primary;
    private bool _primaryShown;
    private readonly (DockPanel Row, TextBlock Text, Button Resume)[] _paused;
    private readonly TextBlock[] _attention = new TextBlock[3];
    private readonly Dictionary<string, TextBlock> _today = new();
    private readonly (TextBlock Value, TextBlock Detail)[] _shares;
    private StatsRange _range = StatsRange.Week;
    private IAppController _controller = null!;
    private BreakType? _pauseScope;

    public DashboardView()
    {
        InitializeComponent();
        _columns = Types.Select(_ => AddColumn()).ToArray();
        _paused = Enumerable.Range(0, 4).Select(i => AddPausedRow(i == 0 ? null : Types[i - 1])).ToArray();
        for (var i = 0; i < _attention.Length; i++)
            AttentionList.Children.Add(_attention[i] = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
        for (var i = 0; i < 12; i++) TodayGrid.ColumnDefinitions.Add(new ColumnDefinition());
        for (var i = 0; i < 4; i++) TodayGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foreach (var label in StatLabels) AddStat(label);
        _shares = new[] { "All breaks", "Eye", "Move", "Long" }.Select(AddShare).ToArray();
        ChartNote.Text = $"Share of offered breaks taken. The dashed line marks the goal of {Adherence.GoalPercent}%.";
        BuildRanges();
        BuildPauseChoices();
        Arrange(wide: true);
        SizeChanged += (_, e) => Arrange(e.NewSize.Width >= WideFrom);
    }

    private void Arrange(bool wide)
    {
        if (_wide == wide) return;
        _wide = wide;
        SideColumn.Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumn(TodayCard, wide ? 1 : 0);
        Grid.SetRow(TodayCard, wide ? 0 : 1);
        TodayCard.Margin = new Thickness(wide ? 20 : 0, 0, 0, 20);

        var places = wide ? WideTiles : NarrowTiles;
        for (var i = 0; i < places.Length; i++)
        {
            var tile = TodayGrid.Children[i];
            Grid.SetRow(tile, places[i].Row);
            Grid.SetColumn(tile, places[i].Column);
            Grid.SetColumnSpan(tile, places[i].Span);
        }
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
        BreakType? about = null;
        if (s.Current is { } current)
        {
            about = current.Type;
            label = $"{Format.Name(current.Type)} break in progress";
            time = TimeText.Countdown(current.Remaining);
        }
        else if (s.Held && s.NextType is { } waiting && s.NextIn == TimeSpan.Zero)
        {
            about = waiting;
            label = $"{Format.Name(waiting)} break is waiting";
            time = "Due";
        }
        else if (s.SnoozedType is { } snoozed && s.SnoozeRemaining is { } remaining)
        {
            about = snoozed;
            label = $"{Format.Name(snoozed)} break snoozed, back in";
            time = TimeText.Countdown(remaining);
        }
        else if (s is { NextType: { } next, NextIn: { } nextIn })
        {
            about = next;
            label = s.Typing ? $"{Format.Name(next)} break starts when you stop typing" : $"{Format.Name(next)} break in";
            time = s.Typing ? "Due" : TimeText.Countdown(nextIn);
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
        if (s.Held && s.Current is null && about is not null) note = Format.Hold(_controller.Busy);
        else if (about is { } type) note = Format.Guidance(type);
        ShowType(about, enabled.Count > 0 && enabled.All(t => t.Pause is not null));
        HeroNote.Text = note;
        HeroNote.Visibility = Show(note.Length > 0);

        for (var i = 0; i < Types.Length; i++)
        {
            var status = s.Types[i];
            var value = !status.Enabled ? "Off"
                : status.Pause is not null ? "Paused"
                : status.Remaining is { } left ? (left > TimeSpan.Zero ? TimeText.Countdown(left) : "Due")
                : "--:--";
            _columns[i].Text = value;
        }
    }

    // The icon and the violet button follow the break that is coming.
    private void ShowType(BreakType? type, bool paused)
    {
        var icon = paused ? "IconPause" : type switch
        {
            BreakType.Move => "IconMove",
            BreakType.Long => "IconLong",
            _ => "IconEye",
        };
        if (_icon != icon) HeroIcon.SetResourceReference(Path.DataProperty, _icon = icon);

        if (_primaryShown && _primary == type) return;
        _primary = type;
        _primaryShown = true;
        Button[] buttons = [StartEye, StartMove, StartLong];
        for (var i = 0; i < buttons.Length; i++)
        {
            if (type == Types[i]) buttons[i].SetResourceReference(StyleProperty, "Primary");
            else buttons[i].ClearValue(StyleProperty);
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

        var streak = stats.StreakDays == 1 ? "1 day" : $"{stats.StreakDays} days";
        UpdateRange(_controller.GetRange(_range), streak);
    }

    private void UpdateRange(RangeStats stats, string streak)
    {
        TypeCounts[] groups = [stats.All, stats.Eye, stats.Move, stats.Long];
        for (var i = 0; i < groups.Length; i++)
        {
            var (counts, (value, detail)) = (groups[i], _shares[i]);
            value.Text = counts.Percent is { } percent ? $"{percent}%" : "–";
            detail.Text = counts.Offered == 0 ? "None yet" : $"{counts.Taken} of {counts.Offered} taken";
            value.SetResourceReference(TextBlock.ForegroundProperty, Adherence.IsLow(counts.Taken, counts.Offered) ? "Alarm" : "Text");
        }

        var low = Adherence.IsLow(stats.All.Taken, stats.All.Offered);
        LowNotice.Visibility = Show(low);
        if (low)
            LowText.Text = $"Below the goal: you took {stats.All.Percent}% of your breaks, and the goal is at least {Adherence.GoalPercent}%."
                + (_controller.Stats.LowPercent is null ? "" : " Until your last 7 days are back above it, Skip has to be held down.");

        while (Chart.Children.Count > stats.Bars.Count) Chart.Children.RemoveAt(Chart.Children.Count - 1);
        while (Chart.Children.Count < stats.Bars.Count) Chart.Children.Add(new DayBar());
        var slim = stats.Bars.Count > 14;
        var every = slim ? (int)Math.Ceiling(stats.Bars.Count / 7.0) : 1;
        for (var i = 0; i < stats.Bars.Count; i++)
            ((DayBar)Chart.Children[i]).Set(stats.Bars[i], i % every == 0 ? Format.BarLabel(stats.Bars[i], stats.Bars) : "", slim);

        Summary.Text = stats.All.Offered == 0 && stats.AverageDailyScreenTime == TimeSpan.Zero
            ? "No history for this period yet."
            : $"Average screen time {TimeText.Duration(stats.AverageDailyScreenTime)} a day  ·  Streak of days at 70% or more: {streak}";
    }

    private (TextBlock, TextBlock) AddShare(string label)
    {
        var name = new TextBlock { Text = label, FontSize = 13 };
        name.SetResourceReference(StyleProperty, "Caption");
        var value = new TextBlock { FontSize = 26, FontWeight = FontWeights.SemiBold };
        var detail = new TextBlock { FontSize = 12.5 };
        detail.SetResourceReference(StyleProperty, "Caption");
        var tile = new Border { Child = new StackPanel { Children = { name, value, detail } }, Margin = new Thickness(6, 0, 6, 0) };
        tile.SetResourceReference(StyleProperty, "Tile");
        Shares.Children.Add(tile);
        return (value, detail);
    }

    private void BuildRanges()
    {
        foreach (var range in Enum.GetValues<StatsRange>())
        {
            var chip = new RadioButton { Content = Format.Name(range), IsChecked = range == _range };
            chip.SetResourceReference(StyleProperty, "Chip");
            chip.Checked += (_, _) =>
            {
                _range = range;
                Update();
            };
            Ranges.Children.Add(chip);
        }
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

    private TextBlock AddColumn()
    {
        var name = new TextBlock { Text = Format.Name(Types[TypeColumns.Children.Count]), FontSize = 13 };
        name.SetResourceReference(StyleProperty, "Caption");
        var value = new TextBlock { FontSize = 26, FontWeight = FontWeights.SemiBold };
        System.Windows.Documents.Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
        var tile = new Border { Child = new StackPanel { Children = { name, value } }, Margin = new Thickness(6, 0, 6, 0) };
        tile.SetResourceReference(StyleProperty, "Tile");
        TypeColumns.Children.Add(tile);
        return value;
    }

    private (DockPanel, TextBlock, Button) AddPausedRow(BreakType? type)
    {
        var resume = new Button { Content = "Resume", Margin = new Thickness(0) };
        AutomationProperties.SetName(resume, type is { } t ? $"Resume {Format.Name(t).ToLowerInvariant()} breaks" : "Resume all breaks");
        resume.Click += (_, _) => _controller.Resume(type);
        DockPanel.SetDock(resume, Dock.Right);
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var row = new DockPanel { Margin = new Thickness(0, 14, 0, 0), Visibility = Visibility.Collapsed, Children = { resume, text } };
        PausedRows.Children.Add(row);
        return (row, text, resume);
    }

    private void AddStat(string label)
    {
        var caption = new TextBlock { Text = label, FontSize = 12.5 };
        caption.SetResourceReference(StyleProperty, "Caption");
        var value = new TextBlock { FontSize = 19, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        AutomationProperties.SetName(value, label);
        // A screen reader reads the name in place of the text, so the value goes in the item status.
        var descriptor = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        descriptor.AddValueChanged(value, (_, _) => AutomationProperties.SetName(value, $"{label}: {value.Text}"));
        var content = new StackPanel { Background = System.Windows.Media.Brushes.Transparent, Children = { caption, value } };
        var tile = new Border { Child = content, Margin = new Thickness(4, 0, 4, 8) };
        tile.SetResourceReference(StyleProperty, "Tile");
        tile.Padding = new Thickness(11, 8, 11, 8);
        // The three type tiles are the narrowest; "None yet" has to fit.
        if (label.EndsWith(" breaks", StringComparison.Ordinal)) value.FontSize = 17;
        TodayGrid.Children.Add(tile);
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
            var button = new Button { Content = text, FontWeight = FontWeights.Normal, MinHeight = 34, Padding = new Thickness(13, 4, 13, 4), Margin = new Thickness(0, 0, 8, 8) };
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
