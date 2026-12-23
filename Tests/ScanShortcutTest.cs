using System;
using System.Collections.Generic;
using System.Windows.Forms;

internal static class ScanShortcutTest
{
    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Scan shortcut diagnostics: " + detail);
    }

    // A fake clock and key state keep these tests independent of Windows input.
    private sealed class Probe
    {
        internal readonly ScanShortcutDiagnostics Diagnostics;
        internal readonly List<string> Lines = new List<string>();
        internal bool Enabled = true, Plain = true, Alternate = true;
        private readonly Keys function;
        private bool pressed;
        private Keys modifiers;
        private int now;

        internal Probe(Keys function = Keys.F6)
        {
            this.function = function;
            Diagnostics = new ScanShortcutDiagnostics(Read, () => now, Lines.Add);
            At(0);
        }

        private bool Read(Keys key)
        {
            Check(OverlayShortcuts.FunctionKeys.Contains(function), "polled an unsupported function key");
            if (key == function) return pressed;
            Check(pressed, "polled modifiers while the scan key was up");
            switch (key)
            {
                case Keys.ControlKey: return (modifiers & Keys.Control) != 0;
                case Keys.Menu: return (modifiers & Keys.Alt) != 0;
                case Keys.ShiftKey: return (modifiers & Keys.Shift) != 0;
                case Keys.LWin: case Keys.RWin: return false;
                default: throw new InvalidOperationException("Read an unrelated key");
            }
        }

        internal void At(int time, bool down = false, Keys mods = Keys.None)
        {
            now = time;
            pressed = down;
            modifiers = mods;
            Diagnostics.Poll(function, Enabled, Plain, Alternate);
        }

        internal void One(string reason, string action)
        {
            Check(Lines.Count == 1 && Lines[0].Contains(reason) && Lines[0].Contains(action),
                "expected one explanation for " + reason + " with " + action);
        }
    }

    internal static void Run()
    {
        var p = new Probe(Keys.F9);
        p.At(20, true);
        p.At(60);
        p.At(390);
        Check(p.Lines.Count == 0, "warned before the delivery grace period");
        p.At(440);
        p.At(900);
        p.One("F9 detected and registered", "Ctrl+Alt+F9");

        p = new Probe { Enabled = false, Plain = false };
        p.At(20, true);
        p.At(500);
        p.One("disabled in Settings", "Ctrl+Alt+F6");
        p = new Probe { Plain = false, Alternate = false };
        p.At(20, true);
        p.At(500);
        p.One("could not register", "another scan key");
        p = new Probe { Alternate = false };
        p.At(20, true, Keys.Control | Keys.Alt);
        p.At(500);
        p.One("Ctrl+Alt+F6 detected", "F6 alone");

        p = new Probe();
        p.At(20, true, Keys.Control);
        p.At(60, true);
        p.At(500, true);
        p.At(900, true, Keys.Shift);
        p.At(1300);
        p.One("Ctrl+F6 is not bound", "Ctrl+Alt+F6");

        p = new Probe();
        p.Diagnostics.Delivered(false); // Message before polling.
        p.At(20, true);
        p.At(500, true);
        p.At(520);
        p.At(600, true, Keys.Control | Keys.Alt);
        p.At(620, true);
        p.Diagnostics.Delivered(true); // Modifiers already up.
        p.At(1050);
        p.At(1100, true);
        p.At(1140);
        p.Diagnostics.Delivered(false); // Message after release.
        p.At(1600);
        Check(p.Lines.Count == 0, "warned for a delivered shortcut");

        p = new Probe();
        p.Diagnostics.Delivered(true);
        p.At(20, true);
        p.At(600);
        p.Diagnostics.Delivered(true);
        p.At(1100);
        p.One("No plain F6 shortcut received", "Fn Lock");

        p = new Probe();
        p.At(20, true);
        p.Diagnostics.Reset();
        p.At(50, true);
        p.At(550, true);
        p.At(600);
        Check(p.Lines.Count == 0, "held key carried across focus changes");
        p.At(620, true);
        p.At(650);
        p.At(700, true, Keys.Control | Keys.Alt);
        p.Diagnostics.Delivered(true);
        p.At(750);
        p.At(1200);
        p.One("F6 detected and registered", "Ctrl+Alt+F6");

        new Probe(Keys.F5).At(100, true);
        new Probe(Keys.None).At(100, true);
    }
}
