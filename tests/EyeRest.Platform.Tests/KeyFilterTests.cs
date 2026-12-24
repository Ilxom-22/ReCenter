using EyeRest.Platform;

namespace EyeRest.Platform.Tests;

public class KeyFilterTests
{
    private const int Tab = 0x09, Enter = 0x0D, Esc = 0x1B, Space = 0x20, PrintScreen = 0x2C, A = 0x41, D = 0x44,
        LWin = 0x5B, RWin = 0x5C, F4 = 0x73, LShift = 0xA0, LCtrl = 0xA2, LAlt = 0xA4;

    private static readonly TimeSpan Later = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan Early = TimeSpan.FromMilliseconds(500);

    [Theory]
    [InlineData(Tab)]
    [InlineData(Enter)]
    [InlineData(Space)]
    [InlineData(A)]
    public void Everything_is_swallowed_in_the_first_second(int vk)
    {
        var filter = new KeyFilter([]);
        Assert.True(filter.Swallow(vk, true, false, Early));
        Assert.True(filter.Swallow(vk, false, false, Early));
    }

    [Theory]
    [InlineData(Tab)]
    [InlineData(Enter)]
    [InlineData(Space)]
    [InlineData(Esc)]
    [InlineData(F4)]
    [InlineData(LAlt)]
    [InlineData(LShift)]
    public void Plain_keys_reach_the_break_screen_after_that(int vk)
    {
        var filter = new KeyFilter([]);
        Assert.False(filter.Swallow(vk, true, false, Later));
        Assert.False(filter.Swallow(vk, false, false, Later));
    }

    [Theory]
    [InlineData(Tab)]
    [InlineData(Esc)]
    [InlineData(F4)]
    [InlineData(Space)]
    public void Alt_combinations_are_swallowed(int vk) =>
        Assert.True(new KeyFilter([]).Swallow(vk, true, true, Later));

    [Theory]
    [InlineData(LWin)]
    [InlineData(RWin)]
    [InlineData(PrintScreen)]
    public void Keys_that_open_things_are_swallowed(int vk) =>
        Assert.True(new KeyFilter([]).Swallow(vk, true, false, Later));

    [Fact]
    public void Win_combinations_are_swallowed_until_Win_is_released()
    {
        var filter = new KeyFilter([]);
        filter.Swallow(LWin, true, false, Later);
        Assert.True(filter.Swallow(D, true, false, Later));
        Assert.True(filter.Swallow(D, false, false, Later));
        Assert.True(filter.Swallow(LWin, false, false, Later));
        Assert.False(filter.Swallow(D, true, false, Later));
    }

    [Fact]
    public void Ctrl_Esc_is_swallowed()
    {
        var filter = new KeyFilter([]);
        Assert.False(filter.Swallow(LCtrl, true, false, Later));
        Assert.True(filter.Swallow(Esc, true, false, Later));
    }

    [Theory]
    [InlineData(LShift)]
    [InlineData(LCtrl)]
    [InlineData(LAlt)]
    [InlineData(LWin)]
    [InlineData(A)]
    public void Release_of_a_key_held_before_the_block_always_passes(int vk)
    {
        var filter = new KeyFilter([vk]);
        filter.Swallow(vk, true, false, Early); // auto-repeat
        Assert.False(filter.Swallow(vk, false, false, Early));
    }

    [Fact]
    public void Release_passes_when_the_press_passed_even_if_a_repeat_was_swallowed()
    {
        var filter = new KeyFilter([]);
        Assert.False(filter.Swallow(Space, true, false, Later));
        Assert.True(filter.Swallow(Space, true, true, Later));
        Assert.False(filter.Swallow(Space, false, false, Later));
    }

    [Fact]
    public void Release_never_seen_pressed_passes() =>
        Assert.False(new KeyFilter([]).Swallow(LShift, false, false, Early));
}
