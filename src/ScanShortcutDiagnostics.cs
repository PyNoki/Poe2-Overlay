using System;
using System.Windows.Forms;

// One press can arrive through WM_HOTKEY, the keyboard device and the
// key-state check. WM_HOTKEY takes priority and has no added delay.
internal sealed class ScanShortcutDiagnostics
{
    private const int RecoveryMs = 100, WarningMs = 400, MaxAgeMs = 600;
    private enum Chord { Plain, Alternate, ControlOnly, Other }

    private sealed class Press
    {
        internal Chord Chord;
        internal int Started;
        internal bool Device;
    }

    private readonly Func<Keys, bool> down;
    private readonly Func<int> ticks;
    private readonly Action<string> log;
    private Press pending;
    private int? deliveredAt, recoveredAt;
    private bool armed, held, deviceHeld, plainDelivered, alternateNote, plainHelpShown;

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

    internal void Reset(Keys scanFunction = Keys.None)
    {
        pending = null;
        deliveredAt = recoveredAt = null;
        held = deviceHeld = false;
        armed = scanFunction != Keys.None && !down(scanFunction);
        plainDelivered = alternateNote = plainHelpShown = false;
    }

    // Compare the original Windows message times, even when a scan has
    // delayed dispatch. TickCount and message times both wrap at 32 bits.
    private static bool SamePress(int? first, int second)
    {
        if (!first.HasValue) return false;
        int delta = unchecked(second - first.Value);
        return delta >= -65 && delta <= 65;
    }

    internal bool Delivered(bool alternate, int messageTime)
    {
        if (!alternate && SamePress(recoveredAt, messageTime))
        {
            log("Ignored a delayed shortcut message for the recovered press.");
            return false;
        }
        if (alternate) alternateNote = !plainDelivered && !plainHelpShown;
        else plainDelivered = true;
        deliveredAt = messageTime;
        pending = null; // An immediate Ctrl+Alt retry also supersedes a pending scan.
        held = true;
        return true;
    }

    // Called only for the selected function key. Keep the key-down latch
    // separate from polling since some games expose no sampled key state.
    internal void DeviceKey(bool released, Keys modifiers, int messageTime)
    {
        if (released)
        {
            deviceHeld = false;
            return;
        }
        if (deviceHeld) return;
        deviceHeld = true;
        if (!armed || SamePress(deliveredAt, messageTime) || SamePress(recoveredAt, messageTime)) return;
        Chord chord = ReadChord(modifiers);
        if (pending != null && !pending.Device && held && pending.Chord != Chord.Plain)
            chord = pending.Chord;
        pending = new Press { Started = messageTime, Chord = chord, Device = true };
    }

    // True asks the caller to dispatch exactly one plain scan after rechecking
    // the focused game and current registration. Modified keys never use this path.
    internal bool Poll(Keys scanFunction, bool plainEnabled, bool plainRegistered, bool alternateRegistered)
    {
        if (!OverlayShortcuts.FunctionKeys.Contains(scanFunction))
        {
            Reset();
            return false;
        }
        bool pressed = down(scanFunction);
        int now = ticks();
        if (!pressed && !deviceHeld) armed = true;
        if (armed && pressed && !held && !deviceHeld && !SamePress(deliveredAt, now) && !SamePress(recoveredAt, now) &&
            !(pending != null && pending.Device && SamePress(pending.Started, now)))
            pending = new Press { Started = now, Chord = ReadChord(Keys.None) };
        held = pressed;

        if (pending != null)
        {
            int age = unchecked(now - pending.Started);
            bool plain = pending.Chord == Chord.Plain;
            bool recover = plain && plainEnabled && plainRegistered;
            if (age >= (recover ? RecoveryMs : WarningMs))
            {
                var missed = pending;
                pending = null;
                if (plain) plainHelpShown = true;
                if (recover)
                {
                    if (age > MaxAgeMs)
                    {
                        log(scanFunction + " press expired before backup dispatch. Try again.");
                        return false;
                    }
                    recoveredAt = missed.Started;
                    plainDelivered = true;
                    log(scanFunction + " recovered by " + (missed.Device ? "keyboard" : "key-state") +
                        " backup. Windows did not deliver the registered shortcut in time.");
                    return true;
                }
                log(Warning(scanFunction.ToString(), missed.Chord, plainEnabled, plainRegistered, alternateRegistered));
            }
        }

        if (alternateNote && !plainDelivered && !plainHelpShown && (pending == null || pending.Chord != Chord.Plain))
        {
            string key = scanFunction.ToString();
            log("Ctrl+Alt+" + key + " received. No plain " + key + " shortcut received since PoE2 gained focus. " +
                (!plainEnabled ? "Enable the plain key in Settings to use it." :
                 !plainRegistered ? "Windows could not register it. Choose another key in Settings." :
                 "If you tried it, check for another overlay or keyboard shortcut using that key."));
            plainHelpShown = true;
        }
        alternateNote = false;
        return false;
    }

    private Chord ReadChord(Keys modifiers)
    {
        if ((modifiers & Keys.Shift) != 0 || (modifiers & Keys.KeyCode) != Keys.None ||
            down(Keys.ShiftKey) || down(Keys.LWin) || down(Keys.RWin)) return Chord.Other;
        bool control = (modifiers & Keys.Control) != 0 || down(Keys.ControlKey);
        bool alt = (modifiers & Keys.Alt) != 0 || down(Keys.Menu);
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
