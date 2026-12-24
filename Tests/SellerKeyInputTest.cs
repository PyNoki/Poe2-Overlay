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
        VerifyPauseChord();
        Check(GameInputAccess.IsGameElevatedAboveOverlay(IntPtr.Zero) == null, "Missing client reported as elevated.");
        Console.WriteLine("PASS  Direct Space, Ctrl+Space pause and resume, F1 through F11 capture, focus and held keys.");
    }

    private static void VerifyPauseChord()
    {
        var game = new IntPtr(42);
        var other = new IntPtr(43);
        bool ctrl = false;
        Keys extra = Keys.None;
        int steps = 0, toggles = 0;
        var space = new GameKeyInput.PressFilter(game, Keys.Space, k => k == Keys.ControlKey ? ctrl : k == extra);
        Action<int> step = time => steps++;
        Action<int> pause = time => toggles++;
        Check(space.TryBind(game, true, pause) && !space.TryBind(other, false, step) &&
            space.TryBind(game, false, step) && !space.TryBind(game, true, step) &&
            !space.TryBind(game, false, pause), "Conflicting Space callbacks.");
        ctrl = true;
        foreach (var ignored in new[] { Keys.ShiftKey, Keys.Menu, Keys.LWin, Keys.RWin })
        {
            extra = ignored;
            Check(!space.Handle(Down, 0, game) && !space.Handle(Up, 0x80, game), "Intercepted an extra modifier.");
        }
        extra = Keys.None;
        Check(!space.Handle(Down, 0x10, game) && !space.Handle(Up, 0x90, game) &&
            !space.Handle(Down, 0, other) && !space.Handle(Down, 0, game) && !space.Handle(Up, 0x80, game) &&
            steps == 0 && toggles == 0, "Injected or foreign Ctrl+Space toggled pause.");

        Check(space.Handle(Down, 0, game) && toggles == 1, "Missed Ctrl+Space.");
        space.Unbind(false);
        ctrl = false;
        Check(space.HasBindings && space.Handle(Down, 0, game) && space.Handle(Up, 0x80, game),
            "Dropped the pause key before its release.");
        Check(!space.Handle(Down, 0, game) && !space.Handle(Up, 0x80, game) && steps == 0 && toggles == 1,
            "Paused Space did not return to the game.");

        ctrl = true;
        Check(space.Handle(Down, 0, game) && toggles == 2 && space.TryBind(game, false, step),
            "Ctrl+Space did not resume.");
        ctrl = false;
        for (int i = 0; i < 32; i++)
            Check(space.Handle(Down, 0, game), "Holding Space leaked a repeat during resume.");
        Check(space.Handle(Up, 0x80, game) && steps == 0 && toggles == 2, "Resume triggered a step or toggled twice.");
        Check(space.Handle(Down, 0, game) && steps == 1, "First fresh Space failed after resume.");
        ctrl = true;
        Check(space.Handle(Down, 0, game) && space.Handle(Up, 0x80, game) && steps == 1 && toggles == 2,
            "Adding Ctrl mid-press triggered pause.");
        space.Unbind(true);
        Check(!space.Handle(Down, 0, game) && !space.Handle(Up, 0x80, game) && steps == 1 && toggles == 2,
            "The old pause chord remained active after a rebind.");
        space.Unbind(false);
        Check(!space.HasBindings, "Stopping left a Space handler active.");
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
