using System.Runtime.InteropServices;

namespace QueensDomainVibes.Platform;

/// <summary>
/// Notices F9 whichever window has focus. It only looks at the key, so the game still receives it.
/// </summary>
public sealed class MuteHotkey
{
    private const int VirtualKeyF9 = 0x78;
    private const int IsDown = 0x8000;
    private const int PressedSinceLastCall = 0x0001;

    private readonly Func<short> _readKey;
    private bool _wasDown;

    public MuteHotkey()
        : this(() => GetAsyncKeyState(VirtualKeyF9))
    {
    }

    public MuteHotkey(Func<short> readKey)
    {
        _readKey = readKey;
        // Forget a press from before the program started.
        _wasDown = (_readKey() & IsDown) != 0;
    }

    /// <summary>Returns true once for each press, including one that began and ended between two calls.</summary>
    public bool WasPressed()
    {
        short state = _readKey();
        bool isDown = (state & IsDown) != 0;
        bool pressed = !_wasDown && (isDown || (state & PressedSinceLastCall) != 0);
        _wasDown = isDown;
        return pressed;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);
}
