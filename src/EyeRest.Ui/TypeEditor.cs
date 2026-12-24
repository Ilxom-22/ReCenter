using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using EyeRest.Contracts;

namespace EyeRest.Ui;

/// <summary>Presets and allowed range in the shown unit; scale is seconds per unit.</summary>
internal sealed record Field(int[] Presets, string Unit, int Scale, string Range);

/// <summary>Switch, interval and length for one break type. The text boxes are the only source of truth.</summary>
public sealed partial class TypeEditor : UserControl
{
    private const double SideBySideFrom = 720;

    private readonly CheckBox _enabled = new();
    private readonly TextBlock _title = new() { FontSize = 17, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _hint = new() { FontSize = 13 };
    private readonly Path _icon = new()
    {
        Width = 22, Height = 22, Stretch = Stretch.Uniform, StrokeThickness = 1.8,
        StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
    };
    private readonly UniformGrid _body = new() { Columns = 2, Margin = new Thickness(-6, 16, -6, -12) };
    private Input _interval = null!, _length = null!;
    private string _name = "";

    public TypeEditor()
    {
        IsTabStop = false;
        Focusable = false;
        AutomationProperties.SetHeadingLevel(_title, AutomationHeadingLevel.Level2);
        _hint.SetResourceReference(StyleProperty, "Caption");
        _icon.SetResourceReference(Shape.StrokeProperty, "AccentText");
        _enabled.SetResourceReference(StyleProperty, "Switch");
        _enabled.VerticalAlignment = VerticalAlignment.Center;
        _enabled.MinWidth = 86;
        _enabled.Margin = new Thickness(12, 0, 0, 0);
        _enabled.Checked += (_, _) => OnEnabled();
        _enabled.Unchecked += (_, _) => OnEnabled();
        DockPanel.SetDock(_enabled, Dock.Right);
        var badge = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 14, 0), Child = _icon };
        badge.SetResourceReference(Border.BackgroundProperty, "IconTile");
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _title, _hint } };
        var header = new DockPanel { Children = { _enabled, badge, titles } };
        var card = new Border { Child = new StackPanel { Children = { header, _body } } };
        card.SetResourceReference(StyleProperty, "Card");
        Content = card;
        SizeChanged += (_, e) => _body.Columns = e.NewSize.Width >= SideBySideFrom ? 2 : 1;
    }

    internal event Action? Edited;

    internal void Configure(string name, string hint, Field interval, Field length)
    {
        _name = name;
        _title.Text = name;
        _icon.SetResourceReference(Path.DataProperty, "Icon" + name.Split(' ')[0]);
        _hint.Text = hint;
        AutomationProperties.SetName(_enabled, $"{name} enabled");
        _interval = AddRow("Every", "interval", interval);
        _length = AddRow("Lasts", "length", length);
    }

    internal void Fill(BreakTypeSettings settings)
    {
        _enabled.IsChecked = settings.Enabled;
        OnEnabled();
        _interval.Fill(settings.IntervalSeconds);
        _length.Fill(settings.LengthSeconds);
    }

    internal BreakTypeSettings? Read(List<string> errors)
    {
        var interval = _interval.Read();
        var length = _length.Read();
        if (interval is null) errors.Add($"{_name} interval: {_interval.Expected}.");
        if (length is null) errors.Add($"{_name} length: {_length.Expected}.");
        return interval is { } i && length is { } l ? new BreakTypeSettings(_enabled.IsChecked == true, i, l) : null;
    }

    private void OnEnabled()
    {
        _enabled.Content = _enabled.IsChecked == true ? "On" : "Off";
        Edited?.Invoke();
    }

    private Input AddRow(string caption, string what, Field field)
    {
        var label = new TextBlock { Text = caption, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var current = new TextBlock { FontSize = 18, FontWeight = FontWeights.SemiBold };
        current.SetResourceReference(TextBlock.ForegroundProperty, "AccentText");
        DockPanel.SetDock(current, Dock.Right);
        var panel = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        var box = new TextBox { Margin = new Thickness(0, 0, 8, 0) };
        var input = new Input(box, field, seconds => current.Text = seconds is { } s ? Shown(s) : "–");
        AutomationProperties.SetName(box, $"{_name} {what}, custom value in {input.Accepts}");

        foreach (var preset in field.Presets)
        {
            var seconds = preset * field.Scale;
            var time = TimeSpan.FromSeconds(seconds);
            var hours = time >= TimeSpan.FromHours(1);
            var chip = new RadioButton { Content = hours ? TimeText.Duration(time) : $"{preset} {field.Unit}" };
            chip.SetResourceReference(StyleProperty, "Chip");
            AutomationProperties.SetName(chip, $"{_name} {what} {(hours ? TimeText.Words(time) : $"{preset} {input.UnitName}")}");
            chip.Checked += (_, _) =>
            {
                // Leave typed text alone when it already means this preset.
                if (input.Read() == seconds) return;
                input.Choose(seconds);
                Edited?.Invoke();
            };
            input.Chips.Add((chip, seconds));
            panel.Children.Add(chip);
        }

        var unit = new TextBlock { Text = input.Label, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        unit.SetResourceReference(StyleProperty, "Caption");
        // Kept together so that wrapping never separates the box from its unit.
        var custom = new StackPanel { Orientation = Orientation.Horizontal, Children = { box, unit } };
        box.TextChanged += (_, _) =>
        {
            input.OnTyped();
            unit.Text = input.Label;
            Edited?.Invoke();
        };

        var head = new DockPanel { Children = { current, label } };
        var tile = new Border { Child = new StackPanel { Children = { head, panel, custom } }, Margin = new Thickness(6, 0, 6, 12) };
        tile.SetResourceReference(StyleProperty, "Tile");
        tile.Padding = new Thickness(16, 12, 16, 14);
        _body.Children.Add(tile);
        return input;
    }

    // Under an hour, odd stored values keep their seconds so the headline value is not cut short.
    private static string Shown(int seconds) => seconds is > 60 and < 3600 && seconds % 60 != 0
        ? $"{seconds / 60} min {seconds % 60} s"
        : TimeText.Duration(TimeSpan.FromSeconds(seconds));

    [GeneratedRegex(@"^[0-9]{1,4}([.,][0-9]{1,2})?$")]
    private static partial Regex Number();

    [GeneratedRegex(@"^([0-9]{1,2}):([0-5][0-9])$")]
    private static partial Regex Clock();

    private sealed class Input(TextBox box, Field spec, Action<int?> show)
    {
        private string? _filledText;
        private int _filledSeconds;

        public List<(RadioButton Chip, int Seconds)> Chips { get; } = [];

        public string UnitName => spec.Unit == "s" ? "seconds" : "minutes";

        public string Accepts => spec.Scale == 1 ? UnitName : "minutes or hours and minutes";

        public string Expected => spec.Scale == 1
            ? "enter a number of seconds"
            : "enter minutes (such as 150) or hours and minutes (such as 2:30, with minutes 00 to 59)";

        /// <summary>The unit of what the box holds now, then the allowed range.</summary>
        public string Label => $"{(spec.Scale > 1 && box.Text.Contains(':') ? "h" : spec.Unit)}  ({spec.Range})";

        public void Fill(int seconds)
        {
            _filledSeconds = seconds;
            _filledText = Show(seconds);
            box.Text = _filledText;
            MarkChips();
        }

        public void Choose(int seconds)
        {
            // The box may already show this text for a stored value with extra seconds.
            _filledText = null;
            box.Text = Show(seconds);
            MarkChips();
        }

        public void OnTyped()
        {
            if (box.Text.Trim() != _filledText) _filledText = null;
            MarkChips();
        }

        private string Show(int seconds) => spec.Scale > 1 && seconds >= 3600
            ? TimeText.HoursMinutes(TimeSpan.FromSeconds(seconds))
            : ((double)seconds / spec.Scale).ToString("0.##", CultureInfo.CurrentCulture);

        public int? Read()
        {
            var text = box.Text.Trim();
            // Untouched text keeps the stored value exactly, even when the shown number is rounded.
            if (text == _filledText) return _filledSeconds;
            if (spec.Scale > 1 && Clock().Match(text) is { Success: true } clock)
                return (int.Parse(clock.Groups[1].Value, CultureInfo.InvariantCulture) * 60
                    + int.Parse(clock.Groups[2].Value, CultureInfo.InvariantCulture)) * 60;
            if (!Number().IsMatch(text) || (spec.Scale == 1 && text.AsSpan().IndexOfAny('.', ',') >= 0)) return null;
            var value = double.Parse(text.Replace(',', '.'), CultureInfo.InvariantCulture);
            return (int)Math.Round(value * spec.Scale);
        }

        public void MarkChips()
        {
            var seconds = Read();
            show(seconds);
            foreach (var (chip, preset) in Chips) chip.IsChecked = preset == seconds;
        }
    }
}
