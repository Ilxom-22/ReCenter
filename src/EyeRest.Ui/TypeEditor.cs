using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using EyeRest.Contracts;

namespace EyeRest.Ui;

/// <summary>Presets and allowed range in the shown unit; scale is seconds per unit.</summary>
internal sealed record Field(int[] Presets, string Unit, int Scale, string Range);

/// <summary>Switch, interval and length for one break type. The text boxes are the only source of truth.</summary>
public sealed partial class TypeEditor : UserControl
{
    private readonly CheckBox _enabled = new();
    private readonly TextBlock _title = new();
    private readonly TextBlock _hint = new() { FontSize = 12, Margin = new Thickness(0, -6, 0, 10) };
    private readonly StackPanel _body = new();
    private Input _interval = null!, _length = null!;
    private string _name = "";

    public TypeEditor()
    {
        IsTabStop = false;
        Focusable = false;
        _title.SetResourceReference(StyleProperty, "Heading");
        _hint.SetResourceReference(StyleProperty, "Caption");
        _enabled.SetResourceReference(StyleProperty, "Switch");
        _enabled.VerticalAlignment = VerticalAlignment.Top;
        _enabled.MinWidth = 76;
        _enabled.Checked += (_, _) => OnEnabled();
        _enabled.Unchecked += (_, _) => OnEnabled();
        DockPanel.SetDock(_enabled, Dock.Right);
        var header = new DockPanel { Children = { _enabled, _title } };
        Content = new StackPanel { Children = { header, _hint, _body } };
    }

    internal event Action? Edited;

    internal void Configure(string name, string hint, Field interval, Field length)
    {
        _name = name;
        _title.Text = name;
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
        if (interval is null) errors.Add($"{_name} interval: enter a number of {_interval.UnitName}.");
        if (length is null) errors.Add($"{_name} length: enter a number of {_length.UnitName}.");
        return interval is { } i && length is { } l ? new BreakTypeSettings(_enabled.IsChecked == true, i, l) : null;
    }

    private void OnEnabled()
    {
        _enabled.Content = _enabled.IsChecked == true ? "On" : "Off";
        Edited?.Invoke();
    }

    private Input AddRow(string caption, string what, Field field)
    {
        var label = new TextBlock { Text = caption, Width = 56, Margin = new Thickness(0, 7, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        label.SetResourceReference(StyleProperty, "Caption");
        var panel = new WrapPanel();
        var box = new TextBox { Margin = new Thickness(6, 0, 6, 6) };
        var input = new Input(box, field);
        AutomationProperties.SetName(box, $"{_name} {what}, custom value in {input.UnitName}");

        foreach (var preset in field.Presets)
        {
            var text = preset.ToString(CultureInfo.InvariantCulture);
            var chip = new RadioButton { Content = $"{text} {field.Unit}" };
            chip.SetResourceReference(StyleProperty, "Chip");
            AutomationProperties.SetName(chip, $"{_name} {what} {text} {input.UnitName}");
            chip.Checked += (_, _) =>
            {
                // Leave typed text alone when it already means this preset.
                if (input.Read() != preset * field.Scale) box.Text = text;
            };
            input.Chips.Add((chip, preset * field.Scale));
            panel.Children.Add(chip);
        }

        var unit = new TextBlock { Text = $"{field.Unit}  ({field.Range})", Margin = new Thickness(0, 7, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        unit.SetResourceReference(StyleProperty, "Caption");
        // Kept together so that wrapping never separates the box from its unit.
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { box, unit } });
        box.TextChanged += (_, _) =>
        {
            input.MarkChips();
            Edited?.Invoke();
        };

        DockPanel.SetDock(label, Dock.Left);
        _body.Children.Add(new DockPanel { Children = { label, panel } });
        return input;
    }

    [GeneratedRegex(@"^[0-9]{1,4}([.,][0-9]{1,2})?$")]
    private static partial Regex Number();

    private sealed class Input(TextBox box, Field spec)
    {
        private string _filledText = "";
        private int _filledSeconds;

        public List<(RadioButton Chip, int Seconds)> Chips { get; } = [];

        public string UnitName => spec.Unit == "s" ? "seconds" : "minutes";

        public void Fill(int seconds)
        {
            _filledSeconds = seconds;
            _filledText = ((double)seconds / spec.Scale).ToString("0.##", CultureInfo.CurrentCulture);
            box.Text = _filledText;
            MarkChips();
        }

        public int? Read()
        {
            var text = box.Text.Trim();
            // Untouched text keeps the stored value exactly, even when the shown number is rounded.
            if (text == _filledText) return _filledSeconds;
            if (!Number().IsMatch(text) || (spec.Scale == 1 && text.AsSpan().IndexOfAny('.', ',') >= 0)) return null;
            var value = double.Parse(text.Replace(',', '.'), CultureInfo.InvariantCulture);
            return (int)Math.Round(value * spec.Scale);
        }

        public void MarkChips()
        {
            var seconds = Read();
            foreach (var (chip, preset) in Chips) chip.IsChecked = preset == seconds;
        }
    }
}
