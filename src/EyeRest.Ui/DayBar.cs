using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using EyeRest.Contracts;

namespace EyeRest.Ui;

/// <summary>One bar of the adherence chart: a wide track with its bar, then its label and the percentage.
/// With many bars there is only room for the bar and, here and there, a label.
/// A UserControl so that screen readers can reach it.</summary>
internal sealed class DayBar : UserControl
{
    private const double TrackHeight = 108, Inset = 7, PlotHeight = TrackHeight - 2 * Inset;

    private readonly Rectangle _track = new() { RadiusX = 12, RadiusY = 12, StrokeThickness = 1 };
    private readonly Rectangle _bar = new() { RadiusX = 7, RadiusY = 7, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(Inset) };
    private readonly TextBlock _none = new() { Text = "No data", FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _day = new() { FontSize = 12 };
    private readonly TextBlock _value = new() { FontSize = 12, FontWeight = FontWeights.SemiBold };
    private readonly DockPanel _labels;
    private readonly StackPanel _panel;
    private (RangeBar, string, bool)? _shown;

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
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(Inset, 0, Inset, Inset + PlotHeight * Adherence.GoalPercent / 100),
        };
        goal.SetResourceReference(Shape.StrokeProperty, "Edge");
        var plot = new Grid { Height = TrackHeight, Children = { _track, _bar, goal, _none } };
        DockPanel.SetDock(_value, Dock.Right);
        _labels = new DockPanel { Margin = new Thickness(2, 6, 2, 0), Children = { _value, _day } };
        Content = _panel = new StackPanel { Background = Brushes.Transparent, Margin = new Thickness(5, 0, 5, 0), Children = { plot, _labels } };
        ToolTipService.SetInitialShowDelay(this, 200);
    }

    /// <param name="label">Under the bar; empty for none.</param>
    /// <param name="slim">Many bars: narrow, no percentage.</param>
    public void Set(RangeBar bar, string label, bool slim)
    {
        if (_shown == (bar, label, slim)) return;
        _shown = (bar, label, slim);
        var percent = bar.Percent;
        _day.Text = label;
        _value.Text = slim ? "" : percent is { } v ? $"{v}%" : "–";
        _panel.Margin = new Thickness(slim ? 1.5 : 5, 0, slim ? 1.5 : 5, 0);
        // A label under a slim bar may run on under its neighbours, which have none.
        _labels.Margin = slim ? new Thickness(0, 6, -80, 0) : new Thickness(2, 6, 2, 0);
        _track.RadiusX = _track.RadiusY = slim ? 4 : 12;
        _bar.Margin = new Thickness(slim ? 1.5 : Inset, Inset, slim ? 1.5 : Inset, Inset);

        _bar.Visibility = percent is null ? Visibility.Collapsed : Visibility.Visible;
        _none.Visibility = percent is null && !slim ? Visibility.Visible : Visibility.Collapsed;
        // Without data there is an empty dashed outline; 0% is a filled track with a sliver.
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
        _bar.SetResourceReference(Shape.FillProperty, Adherence.IsLow(bar.Taken, bar.Offered) ? "Alarm" : "Bar");
        _bar.Height = percent is { } p ? Math.Max(4, PlotHeight * p / 100.0) : 0;
        _bar.RadiusX = _bar.RadiusY = Math.Min(slim ? 3 : 7, _bar.Height / 2);

        var text = $"{Format.Dates(bar.From, bar.To)}: " + (percent is { } share
            ? $"{share}% taken ({bar.Taken} of {bar.Offered})"
            : bar.ScreenTime > TimeSpan.Zero ? "no breaks offered" : "no data")
            + (bar.ScreenTime > TimeSpan.Zero ? $", screen time {TimeText.Duration(bar.ScreenTime)}" : "");
        ToolTip = text;
        AutomationProperties.SetName(this, text);
    }
}
