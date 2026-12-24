using System;
using System.Windows.Forms;

// Synthetic keyboard messages only. Never install a hook, send keys or read
// the actual keyboard, active window or clipboard during automated tests.
internal static class SellerKeyInputTest
{
    private const int Down = 0x100, Up = 0x101, SysDown = 0x104, SysUp = 0x105;

    private static void Check(bool passed, string reason)
    {
        if (!passed) throw new InvalidOperationException("Game key capture. " + reason);
    }

    internal static void Run()
    {
        foreach (var unsupported in new[] { Keys.None, Keys.C, Keys.Enter, Keys.F12, Keys.Control | Keys.Space })
            Check(!GameKeyInput.Supports(unsupported), "Accepted an unrelated key or a chord.");
        Verify(Keys.Space);
        for (int i = 0; i < 11; i++) Verify((Keys)((int)Keys.F1 + i));
        Check(GameInputAccess.IsGameElevatedAboveOverlay(IntPtr.Zero) == null, "Missing client reported as elevated.");
        Console.WriteLine("PASS  Direct Space and F1 through F11 capture, modifier exclusion, focus and held keys.");
    }

    private static void Verify(Keys key)
    {
        Check(GameKeyInput.Supports(key), "Unsupported shortcut " + key);
        var game = new IntPtr(42);
        var other = new IntPtr(43);
        int count = 0;
        Keys held = key;
        var filter = new GameKeyInput.PressFilter(game, key, k => k == held, time => count++);
        int down = key == Keys.F10 ? SysDown : Down;
        int up = key == Keys.F10 ? SysUp : Up;
        held = Keys.None;
        Check(!filter.Handle(down, 0, game) && !filter.Handle(up, 0x80, game) && count == 0,
            "Claimed a key held when capture began.");
        Check(!filter.Handle(down, 0x10, game) && !filter.Handle(up, 0x90, game) &&
            !filter.Handle(down, 0x02, game) && !filter.Handle(0, 0, game) && count == 0,
            "Injected or invalid events triggered a step.");

        foreach (var modifier in new[] { Keys.ShiftKey, Keys.ControlKey, Keys.Menu, Keys.LWin, Keys.RWin })
        {
            held = modifier;
            Check(!filter.Handle(down, 0, game), "Intercepted a modified key.");
            held = Keys.None;
            Check(!filter.Handle(down, 0, game) && !filter.Handle(up, 0x80, game) && count == 0,
                "Releasing a modifier turned a repeat into a new action.");
        }
        Check(!filter.Handle(SysDown, 0x20, game) && !filter.Handle(SysUp, 0x80, game) && count == 0,
            "Lost the Alt flag from a system message.");
        Check(!filter.Handle(down, 0, other) && !filter.Handle(down, 0, game) &&
            !filter.Handle(up, 0x80, game) && count == 0, "Captured a press begun in another app.");

        Check(filter.Handle(down, 0, game, 241) && count == 1 && filter.Captured(241) && !filter.Captured(242),
            "Missed the initial physical key or lost duplicate detection.");
        Check(!filter.Handle(up, 0x90, game), "Intercepted an injected release.");
        held = Keys.ControlKey;
        Check(filter.Handle(down, 0, game) && filter.Handle(up, 0x80, game) && count == 1,
            "Repeats advanced the draft or the release leaked to the game.");
        held = Keys.None;
        Check(filter.Handle(down, 0, game) && count == 2 && !filter.Handle(up, 0x80, other),
            "Missed the second press or blocked another window.");
        Check(filter.Handle(down, 0, game) && !filter.Handle(down, 0, IntPtr.Zero) &&
            !filter.Handle(down, 0, game) && !filter.Handle(up, 0x80, game) && count == 3,
            "An interrupted hold resumed on focus return.");

        var closing = new GameKeyInput.PressFilter(game, key, k => false,
            delegate { throw new InvalidOperationException(); });
        Check(!closing.Handle(down, 0, game) && !closing.Handle(up, 0x80, game),
            "Kept the key after the desk closed.");
    }
}
