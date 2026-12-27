using QueensDomainVibes.Platform;
using Xunit;

namespace QueensDomainVibes.Tests;

public sealed class MuteHotkeyTests
{
    private const short Up = 0;
    private const short Down = unchecked((short)0x8000);
    private const short Tapped = 0x0001;
    private const short DownAndTapped = unchecked((short)0x8001);

    [Fact]
    public void ReportsEachPressOnce()
    {
        // Before the start, a held key, its release, a tap between two calls, and another press.
        var states = new Queue<short>([Tapped, Up, DownAndTapped, Down, DownAndTapped, Up, Up, Tapped, Up, Down]);
        var hotkey = new MuteHotkey(states.Dequeue);

        bool[] pressed = [.. Enumerable.Range(0, states.Count).Select(_ => hotkey.WasPressed())];

        Assert.Equal([false, true, false, false, false, false, true, false, true], pressed);
    }

    [Fact]
    public void KeyHeldAtStart_IsNotAPress()
    {
        var states = new Queue<short>([DownAndTapped, Down, Up, Down]);
        var hotkey = new MuteHotkey(states.Dequeue);

        Assert.False(hotkey.WasPressed());
        Assert.False(hotkey.WasPressed());
        Assert.True(hotkey.WasPressed());
    }
}
