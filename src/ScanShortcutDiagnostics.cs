using System;
using System.Collections.Generic;
using System.Windows.Forms;

// Called on the UI thread only while PoE2 has focus. Polling never triggers a scan.
internal sealed class ScanShortcutDiagnostics
{
    private const int GraceMs = 400;
    private enum Chord { Plain, Alternate, ControlOnly, Other }

    private sealed class Press
    {
        internal Chord Chord;
        internal int Started;
    }

    private readonly Func<Keys, bool> down;
    private readonly Func<int> ticks;
    private readonly Action<string> log;
    private readonly List<Press> pending = new List<Press>();
    private Press current;
    private bool held, plainDelivered, alternateNote, plainHelpShown;

    internal ScanShortcutDiagnostics()
        : this(VendorDismissal.IsKeyDown, () => Environment.TickCount,
            message => DebugLog.Write("Shortcuts", message)) { }

    internal ScanShortcutDiagnostics(Func<Keys, bool> down, Func<int> ticks, Action<string> log)
    {
        this.down = down;
        this.ticks = ticks;
        this.log = log;
        Reset();
    }

    internal void Reset()
    {
        pending.Clear();
        current = null;
        held = true; // Wait for release if the key was held while switching windows.
        plainDelivered = alternateNote = plainHelpShown = false;
    }

    internal void Delivered(bool alternate)
    {
        if (alternate) alternateNote = !plainDelivered && !plainHelpShown;
        else plainDelivered = true;

        // A hotkey can arrive before the first poll, while held (even after
        // modifiers have changed), or just after a quick tap was released.
        if (current != null) pending.Remove(current);
        else if (!held)
        {
            Chord expected = alternate ? Chord.Alternate : Chord.Plain;
            int index = pending.FindLastIndex(press => press.Chord == expected);
            if (index >= 0) pending.RemoveAt(index);
        }
        current = null;
        held = true;
    }

    internal void Poll(Keys scanFunction, bool plainEnabled, bool plainRegistered, bool alternateRegistered)
    {
        if (!OverlayShortcuts.FunctionKeys.Contains(scanFunction))
        {
            Reset();
            return;
        }
        bool pressed = down(scanFunction);
        int now = ticks();
        if (pressed && !held)
        {
            current = new Press { Started = now, Chord = ReadChord() };
            pending.Add(current);
        }
        else if (!pressed) current = null;
        held = pressed;

        while (pending.Count > 0 && unchecked(now - pending[0].Started) >= GraceMs)
        {
            var missed = pending[0];
            pending.RemoveAt(0);
            if (missed.Chord == Chord.Plain) plainHelpShown = true;
            log(Warning(scanFunction.ToString(), missed.Chord, plainEnabled, plainRegistered, alternateRegistered));
        }

        // A remapped function key may never be visible to Windows. Report
        // only what was delivered, without implying that a plain press occurred.
        if (alternateNote && !plainDelivered && !plainHelpShown && !pending.Exists(p => p.Chord == Chord.Plain))
        {
            string key = scanFunction.ToString();
            log("Ctrl+Alt+" + key + " received. No plain " + key + " shortcut received since PoE2 gained focus. " +
                (!plainEnabled ? "Enable the plain key in Settings to use it." :
                 !plainRegistered ? "Windows could not register it. Choose another key in Settings." :
                 "If needed, check Fn Lock or choose another scan key in Settings."));
            plainHelpShown = true;
        }
        alternateNote = false;
    }

    private Chord ReadChord()
    {
        if (down(Keys.ShiftKey) || down(Keys.LWin) || down(Keys.RWin)) return Chord.Other;
        bool control = down(Keys.ControlKey), alt = down(Keys.Menu);
        if (control) return alt ? Chord.Alternate : Chord.ControlOnly;
        return alt ? Chord.Other : Chord.Plain;
    }

    private static string Warning(string key, Chord chord, bool enabled, bool plain, bool alternate)
    {
        string other = "Ctrl+Alt+" + key;
        string hint = chord != Chord.Alternate && alternate ? " Try " + other + "." :
            chord != Chord.Plain && enabled && plain ? " Try " + key + " alone." :
            " Choose another scan key in Settings.";
        if (chord == Chord.ControlOnly) return "Ctrl+" + key + " is not bound to scan." + hint;
        if (chord == Chord.Other) return key + " with these modifiers is not bound to scan." + hint;
        if (chord == Chord.Plain && !enabled)
            return key + " alone is disabled in Settings." + (alternate ? hint : " Enable the plain key there.");
        string shortcut = chord == Chord.Alternate ? other : key;
        if (!(chord == Chord.Alternate ? alternate : plain))
            return shortcut + " detected. Windows could not register this shortcut." + hint;
        return shortcut + " detected and registered, but no shortcut message arrived. Check for a conflicting key binding." + hint;
    }
}
