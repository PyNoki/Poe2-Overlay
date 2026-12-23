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
        internal int Recoveries;
        private readonly Keys function;
        private readonly ScanKeyInput.PacketFilter packets;
        private bool pressed, inPacket;
        private Keys modifiers;
        private int now;

        internal Probe(Keys function = Keys.F6)
        {
            this.function = function;
            Diagnostics = new ScanShortcutDiagnostics(Read, () => now, Lines.Add);
            packets = new ScanKeyInput.PacketFilter(function);
            At(0);
        }

        private bool Read(Keys key)
        {
            Check(OverlayShortcuts.FunctionKeys.Contains(function), "polled an unsupported function key");
            if (key == function) return pressed;
            Check(pressed || inPacket, "polled modifiers while the scan key was up");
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
            if (Diagnostics.Poll(function, Enabled, Plain, Alternate)) Recoveries++;
        }

        internal void Packet(int time, Keys key, ushort flags = 0, ushort code = 0)
        {
            inPacket = true;
            packets.Receive(key, code, flags, time, Diagnostics.DeviceKey);
            inPacket = false;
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
        p.At(119);
        Check(p.Lines.Count == 0, "warned before the delivery grace period");
        p.At(120);
        p.At(900);
        p.One("F9 recovered", "key-state");
        Check(p.Recoveries == 1, "missed sampled plain key");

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
        p.Diagnostics.Delivered(false, 10); // Message before polling.
        p.At(20, true);
        p.At(500, true);
        p.At(520);
        p.At(600, true, Keys.Control | Keys.Alt);
        p.At(620, true);
        p.Diagnostics.Delivered(true, 600); // Modifiers already up.
        p.At(1050);
        p.At(1100, true);
        p.At(1140);
        p.Diagnostics.Delivered(false, 1100); // Message after release.
        p.At(1600);
        Check(p.Lines.Count == 0, "warned for a delivered shortcut");

        p = new Probe();
        p.Diagnostics.Delivered(true, 10);
        p.At(20, true);
        p.At(600);
        p.Diagnostics.Delivered(true, 750);
        p.At(1100);
        p.One("No plain F6 shortcut received", "another overlay");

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
        p.Diagnostics.Delivered(true, 700);
        p.At(750);
        p.At(1200);
        Check(p.Recoveries == 0, "alternate retry was followed by a duplicate backup scan");

        new Probe(Keys.F5).At(100, true);
        new Probe(Keys.None).At(100, true);
        DeviceRecovery();
        CopyChord();
    }

    private static void CopyChord()
    {
        var filter = new ScanKeyInput.PacketFilter(Keys.F6);
        int copies = 0, scans = 0;
        Action onCopy = () => copies++;
        Action<bool, Keys, int> onKey = (released, modifiers, time) => scans++;
        Action<Keys, ushort> packet = (key, flags) => filter.Receive(key, 0, flags, 10, onKey, onCopy);

        packet(Keys.C, 0);
        packet(Keys.ControlKey, 0);
        packet(Keys.C, 0);
        packet(Keys.C, 1);
        filter.Receive(Keys.C, 0, 0, 10, onKey);
        packet(Keys.C, 0);
        packet(Keys.C, 1);
        packet(Keys.V, 0);
        packet(Keys.C, 2);
        packet(Keys.C, 4);
        filter.Receive(Keys.C, 0xff, 0, 10, onKey, onCopy);
        Check(copies == 0, "existing press or invalid packet triggered a copy");

        foreach (Keys modifier in new[] { Keys.Menu, Keys.RMenu, Keys.ShiftKey, Keys.LWin, Keys.RWin })
        {
            packet(modifier, 0);
            packet(Keys.C, 0);
            packet(modifier, 1);
            packet(Keys.C, 0);
            packet(Keys.C, 1);
        }
        Check(copies == 0, "modified chord triggered a copy");
        packet(Keys.C, 0);
        packet(Keys.C, 0);
        packet(Keys.C, 1);
        Check(copies == 1 && scans == 0, "Ctrl+C missed, repeated or started a scan");

        packet(Keys.ControlKey, 2);
        packet(Keys.ControlKey, 1);
        packet(Keys.C, 0);
        Check(copies == 2, "right Ctrl+C missed after left Ctrl release");
        filter.Reset();
        packet(Keys.LControlKey, 0);
        packet(Keys.C, 0);
        Check(copies == 3, "reset left the copy latch held");
        filter.Reset();
        packet(Keys.C, 0);
        packet(Keys.F6, 0);
        Check(copies == 3 && scans == 1, "reset retained Ctrl or blocked normal scan delivery");

        filter = new ScanKeyInput.PacketFilter(Keys.None);
        packet(Keys.ControlKey, 0);
        packet(Keys.C, 0);
        Check(copies == 3, "inactive filter triggered a copy");
    }

    private static void DeviceRecovery()
    {
        // No hotkey message and no observed key state. A short tap still works.
        foreach (Keys key in OverlayShortcuts.FunctionKeys)
        {
            var tap = new Probe(key);
            tap.Packet(20, key);
            tap.Packet(27, key, 1);
            tap.At(119);
            Check(tap.Recoveries == 0, "no grace for the normal shortcut");
            tap.At(120);
            tap.At(200);
            tap.One(key + " recovered", "keyboard");
            Check(tap.Recoveries == 1 && !tap.Diagnostics.Delivered(false, 21),
                "delayed Windows message closed the recovered scan");
            Check(tap.Diagnostics.Delivered(false, 260), "blocked a separate toggle press");
        }
        var p = new Probe();
        p.Packet(20, Keys.F6);
        p.At(40, true);
        p.At(130, true);
        p.Packet(600, Keys.F6);
        p.At(720);
        p.Packet(900, Keys.F6);
        p.At(1100);
        Check(p.Recoveries == 1, "held key or two observers started a second scan");
        p.Packet(1150, Keys.F6, 1);
        p.Packet(1200, Keys.F6);
        p.At(1310);
        Check(p.Recoveries == 2, "release did not permit a second scan");

        p = new Probe();
        p.Diagnostics.Delivered(false, 100);
        p.At(180);
        p.Packet(100, Keys.F6);
        p.Packet(130, Keys.F6, 1);
        p.At(300);
        p.Packet(410, Keys.F6);
        p.Packet(415, Keys.F6, 1);
        p.Diagnostics.Delivered(false, 410);
        p.At(550);
        Check(p.Recoveries == 0 && p.Lines.Count == 0, "ordinary message order duplicated a scan");

        foreach (Keys modifier in new[] { Keys.ControlKey, Keys.Menu, Keys.ShiftKey, Keys.RWin })
        {
            p = new Probe();
            p.Packet(10, modifier);
            p.Packet(20, Keys.F6);
            p.Packet(30, modifier, 1);
            p.At(60, true);
            p.At(500);
            Check(p.Recoveries == 0 && p.Lines.Count == 1, "modified press became a plain scan");
        }
        p = new Probe();
        p.Packet(5, Keys.ControlKey);
        p.Packet(8, Keys.ControlKey, 2);
        p.Packet(10, Keys.ControlKey, 1);
        p.Packet(15, Keys.Menu);
        p.Packet(20, Keys.F6);
        p.At(145);
        p.Diagnostics.Delivered(true, 20);
        p.At(500);
        Check(p.Recoveries == 0, "Ctrl+Alt triggered the plain backup");

        p = new Probe();
        p.Packet(1, Keys.ControlKey);
        p.Packet(2, Keys.F6);
        p.Packet(5, Keys.F6, 1);
        p.Packet(8, Keys.ControlKey, 1);
        p.At(20, true);
        p.At(150);
        p.At(420);
        p.One("Ctrl+F6 is not bound", "Ctrl+Alt+F6");
        Check(p.Recoveries == 0, "late poll lost the modifier of a fast tap");

        p = new Probe(Keys.F8);
        p.Packet(20, Keys.F6);
        p.Packet(30, Keys.F5);
        p.Packet(50, Keys.F8, 4);
        p.Packet(60, Keys.F8, 0, 0xff);
        p.At(200);
        Check(p.Recoveries == 0 && p.Lines.Count == 0, "other keys or invalid packets reached the scanner");
        p.Packet(300, Keys.F8);
        p.Diagnostics.Reset();
        p.Packet(350, Keys.F8);
        p.At(480);
        Check(p.Recoveries == 0, "key crossed a focus boundary");

        p = new Probe { Enabled = false };
        p.Packet(40, Keys.F6);
        p.At(480);
        p.One("disabled", "Ctrl+Alt+F6");
        Check(p.Recoveries == 0, "disabled plain key recovered");
        p = new Probe { Plain = false };
        p.Packet(40, Keys.F6);
        p.At(480);
        Check(p.Recoveries == 0, "unregistered key recovered");
        p = new Probe();
        p.Packet(40, Keys.F6);
        p.At(1600);
        Check(p.Recoveries == 0, "stale input started a scan");
        p = new Probe();
        p.Packet(int.MaxValue - 50, Keys.F6);
        p.At(int.MinValue + 60);
        Check(p.Recoveries == 1, "tick counter rollover");
    }
}
