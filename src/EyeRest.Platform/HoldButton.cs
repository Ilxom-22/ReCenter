using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace EyeRest.Platform;

/// <summary>A button that can ask to be held down (mouse, touch, Space or Enter) before it counts as clicked (T14).</summary>
internal sealed class HoldButton : Button
{
    public static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(2.5);

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
    private long _since;
    private bool _byHand;

    public HoldButton()
    {
        _timer.Tick += (_, _) => Grow();
        LostKeyboardFocus += (_, _) => Cancel();
        MouseLeave += (_, _) => Cancel();
    }

    public bool MustHold { get; set; }
    public Color FillColor { get; set; }
    internal bool IsHeld => _timer.IsEnabled;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) => ByHand(() => base.OnMouseLeftButtonDown(e), Start);

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ByHand(() => base.OnMouseLeftButtonUp(e), Cancel);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var press = e.Key is Key.Space or Key.Enter;
        ByHand(() => base.OnKeyDown(e), press && !e.IsRepeat ? Start : null);
    }

    protected override void OnKeyUp(KeyEventArgs e) => ByHand(() => base.OnKeyUp(e), e.Key is Key.Space or Key.Enter ? Cancel : null);

    // Screen readers press the button without mouse or keys, and cannot hold it; for them one press is enough.
    protected override void OnClick()
    {
        if (!MustHold || !_byHand) base.OnClick();
    }

    private void ByHand(Action input, Action? after)
    {
        _byHand = true;
        try { input(); }
        finally { _byHand = false; }
        if (MustHold) after?.Invoke();
    }

    private void Start()
    {
        _since = Environment.TickCount64;
        _timer.Start();
    }

    private void Cancel()
    {
        if (!_timer.IsEnabled) return;
        _timer.Stop();
        ClearValue(BackgroundProperty);
    }

    private void Grow()
    {
        var part = (Environment.TickCount64 - _since) / HoldTime.TotalMilliseconds;
        if (part >= 1)
        {
            Cancel();
            base.OnClick();
            return;
        }
        ClearValue(BackgroundProperty);
        var rest = (Background as SolidColorBrush)?.Color ?? Colors.Transparent;
        Background = new LinearGradientBrush(
            new GradientStopCollection { new(FillColor, 0), new(FillColor, part), new(rest, part), new(rest, 1) }, new Point(0, 0), new Point(1, 0));
    }
}
