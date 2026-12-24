using EyeRest.Contracts;

namespace EyeRest.Platform.Tests;

public class InputTests
{
    private static void OnSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { action(); } catch (Exception e) { error = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) throw new InvalidOperationException("on the STA thread", error);
    }

    [Fact]
    public void Before_the_first_key_it_reads_as_long_ago() => OnSta(() =>
    {
        using var input = new InputMonitor { WatchKeys = true };
        Assert.True(input.WatchKeys);
        Assert.True(input.SinceLastKey > TimeSpan.FromHours(1));
        Assert.True(input.SinceLastInput >= TimeSpan.Zero);
        input.WatchKeys = false;
        Assert.False(input.WatchKeys);
    });

    [Fact]
    public void A_combination_in_use_is_refused_and_the_old_one_stays() => OnSta(() =>
    {
        using var first = new Hotkey();
        using var second = new Hotkey();
        if (!first.Set(BreakShortcut.CtrlShiftF9)) return; // in use on this computer
        Assert.False(second.Set(BreakShortcut.CtrlShiftF9));
        Assert.True(second.Set(BreakShortcut.None));
        Assert.True(first.Set(BreakShortcut.None));
        Assert.True(second.Set(BreakShortcut.CtrlShiftF9));
    });

    [Fact]
    public async Task Media_controls_answer_without_error()
    {
        var media = new MediaPlayers();
        media.Forget();
        media.Resume();
        await media.Idle;
    }
}
