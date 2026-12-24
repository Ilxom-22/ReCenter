using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using EyeRest.Contracts;

namespace EyeRest.Ui;

/// <summary>One day of the 7-day chart: a wide track with its bar, then the day and the percentage.
/// A UserControl so that screen readers can reach it.</summary>
internal sealed class DayBar : UserControl
{
    private const double TrackHeight = 108, Inset = 7, PlotHeight = TrackHeight - 2 * Inset;

    private readonly Rectangle _track = new() { RadiusX = 12, RadiusY = 12, StrokeThickness = 1 };
    private readonly Rectangle _bar = new() { RadiusX = 7, RadiusY = 7, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(Inset) };
    private readonly TextBlock _none = new() { Text = "No data", FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _day = new() { FontSize = 12 };
    private readonly TextBlock _value = new() { FontSize = 12, FontWeight = FontWeights.SemiBold };
    private (DayStats, bool)? _shown;

    public DayBar()
    {
        IsTabStop = false;
        Focusable = false;
        _track.SetResourceReference(Shape.StrokeProperty, "TileEdge");
        _bar.SetResourceReference(Shape.FillProperty, "Bar");
        _none.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        _day.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        var goal = new Line
        {
            X2 = 1, Stretch = Stretch.Fill, Height = 1, StrokeThickness = 1, StrokeDashArray = [4, 4], Opacity = 0.6,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(Inset, 0, Inset, Inset + PlotHeight * 0.7),
        };
        goal.SetResourceReference(Shape.StrokeProperty, "Edge");
        var plot = new Grid { Height = TrackHeight, Children = { _track, _bar, goal, _none } };
        DockPanel.SetDock(_value, Dock.Right);
        var labels = new DockPanel { Margin = new Thickness(2, 6, 2, 0), Children = { _value, _day } };
        Content = new StackPanel { Background = Brushes.Transparent, Margin = new Thickness(5, 0, 5, 0), Children = { plot, labels } };
        ToolTipService.SetInitialShowDelay(this, 200);
    }

    public void Set(DayStats day, bool today)
    {
        if (_shown == (day, today)) return;
        _shown = (day, today);
        _day.Text = today ? "Today" : day.Date.ToString("ddd", CultureInfo.InvariantCulture);
        var percent = day.TakenPercent;
        _bar.Visibility = percent is null ? Visibility.Collapsed : Visibility.Visible;
        _none.Visibility = percent is null ? Visibility.Visible : Visibility.Collapsed;
        // A day without data is an empty dashed outline; 0% is a filled track with a sliver.
        if (percent is null)
        {
            _track.Fill = Brushes.Transparent;
            _track.StrokeDashArray = [4, 3];
        }
        else
        {
            _track.SetResourceReference(Shape.FillProperty, "Track");
            _track.StrokeDashArray = null;
        }
        _bar.Height = percent is { } p ? Math.Max(4, PlotHeight * Math.Clamp(p, 0, 100) / 100) : 0;
        _bar.RadiusX = _bar.RadiusY = Math.Min(7, _bar.Height / 2);
        _value.Text = percent is { } v ? $"{Math.Round(v)}%" : "–";

        var date = today ? "Today" : day.Date.ToString("ddd d MMM", CultureInfo.InvariantCulture);
        var text = percent is null
            ? day.ScreenTime > TimeSpan.Zero
                ? $"{date}: no breaks offered, screen time {TimeText.Duration(day.ScreenTime)}"
                : $"{date}: no data"
            : $"{date}: {Math.Round(percent.Value)}% taken ({day.Taken} of {day.Offered}), screen time {TimeText.Duration(day.ScreenTime)}";
        ToolTip = text;
        AutomationProperties.SetName(this, text);
    }
}
