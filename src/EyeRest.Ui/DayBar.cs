using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using EyeRest.Contracts;

namespace EyeRest.Ui;

/// <summary>One day of the 7-day chart. A UserControl so that screen readers can reach it.</summary>
internal sealed class DayBar : UserControl
{
    private const double ValueHeight = 18, PlotHeight = 90;
    public const double GoalTop = ValueHeight + PlotHeight * 0.3;

    private readonly TextBlock _value = new() { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly Rectangle _bar = new() { Width = 28, RadiusX = 3, RadiusY = 3, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly Line _empty = new() { X2 = 28, StrokeThickness = 2, StrokeDashArray = [2, 2], HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly TextBlock _day = new() { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
    private (DayStats, bool)? _shown;

    public DayBar()
    {
        IsTabStop = false;
        Focusable = false;
        _bar.SetResourceReference(Shape.FillProperty, "Accent");
        _empty.SetResourceReference(Shape.StrokeProperty, "Edge");
        _day.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        _value.SetResourceReference(TextBlock.BackgroundProperty, "Bg");
        _value.Padding = new Thickness(2, 0, 2, 0);
        var plot = new Grid { Height = ValueHeight + PlotHeight };
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Children = { _value, _bar } };
        plot.Children.Add(stack);
        plot.Children.Add(_empty);
        Content = new StackPanel { Background = Brushes.Transparent, Children = { plot, _day } };
        ToolTipService.SetInitialShowDelay(this, 200);
    }

    public void Set(DayStats day, bool today)
    {
        if (_shown == (day, today)) return;
        _shown = (day, today);
        var name = today ? "Today" : day.Date.ToString("ddd", CultureInfo.InvariantCulture);
        _day.Text = name;
        var percent = day.TakenPercent;
        _bar.Visibility = percent is null ? Visibility.Collapsed : Visibility.Visible;
        _empty.Visibility = percent is null ? Visibility.Visible : Visibility.Collapsed;
        // 0% keeps a visible sliver, so it never looks like a day without data.
        _bar.Height = percent is { } p ? Math.Max(3, PlotHeight * Math.Clamp(p, 0, 100) / 100) : 0;
        _value.Text = percent is { } v ? $"{Math.Round(v)}%" : "No data";
        _value.SetResourceReference(TextBlock.ForegroundProperty, percent is null ? "Muted" : "Text");
        _value.Margin = new Thickness(0, 0, 0, percent is null ? 6 : 2);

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
