namespace EyeRest.Platform;

/// <summary>Decides which keys the break screen swallows. Pure; one instance per block.</summary>
internal sealed class KeyFilter
{
    public static readonly TimeSpan InputGrace = TimeSpan.FromSeconds(1);

    private const int Tab = 0x09, Escape = 0x1B, Space = 0x20, PrintScreen = 0x2C, LWin = 0x5B, RWin = 0x5C,
        F4 = 0x73, Ctrl = 0x11, LCtrl = 0xA2, RCtrl = 0xA3;

    // Keys the system believes are down: their key-up must always get through.
    private readonly HashSet<int> _passed;
    private readonly HashSet<int> _swallowed = new();
    private readonly HashSet<int> _down;

    public KeyFilter(IEnumerable<int> heldAtStart)
    {
        _passed = new HashSet<int>(heldAtStart);
        _down = new HashSet<int>(_passed);
    }

    public bool Swallow(int vk, bool isDown, bool altDown, TimeSpan sinceStart)
    {
        if (!isDown)
        {
            _down.Remove(vk);
            var swallowedDown = _swallowed.Remove(vk);
            return !_passed.Remove(vk) && swallowedDown;
        }

        _down.Add(vk);
        if (ShouldBlock(vk, altDown, sinceStart))
        {
            _swallowed.Add(vk);
            return true;
        }
        _passed.Add(vk);
        return false;
    }

    private bool ShouldBlock(int vk, bool altDown, TimeSpan sinceStart)
    {
        if (sinceStart < InputGrace) return true;
        if (vk is LWin or RWin || _down.Contains(LWin) || _down.Contains(RWin)) return true;
        if (altDown && vk is Tab or Escape or F4 or Space) return true;
        if (vk == Escape && (_down.Contains(Ctrl) || _down.Contains(LCtrl) || _down.Contains(RCtrl))) return true;
        // Snipping tool, and browser / mail / app launch keys, would open something over the cover.
        return vk is PrintScreen or (>= 0xA6 and <= 0xAC) or (>= 0xB4 and <= 0xB7);
    }
}
