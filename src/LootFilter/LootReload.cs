using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// One explicit Apply & reload click. The game must already have the filter
// selected and chat closed. Windows can confirm key delivery, not the reload.
internal static class LootReload
{
    internal const string Command = "/reloaditemfilter";
    private const string LostTarget = "PoE2 lost focus. Close chat and try Apply & reload again.";
    private const string InputConflict = "Input interrupted the reload. Close chat and release held keys before retrying.";
    private const string ClipboardConflict = "Clipboard busy or changed. Check chat before continuing.";
    private static int sending;

    // SetForegroundWindow can return while the other thread is still activating.
    // Keep the editor up until PoE2 owns focus. Only the editor and a transient
    // null foreground are expected on the way there, never a third window.
    internal sealed class Handoff
    {
        private readonly IntPtr editor, target;
        private readonly Rectangle area;
        private long focusedAt = -1;
        internal string Error { get; private set; }

        internal Handoff(IntPtr editor, IntPtr target, Rectangle area)
        {
            this.editor = editor;
            this.target = target;
            this.area = area;
        }

        internal bool Ready(IntPtr foreground, Rectangle current, bool interrupted, bool held,
            bool clipboardBusy, long elapsedMs)
        {
            if (Error != null) return false;
            if (interrupted) Error = InputConflict;
            else if (target == IntPtr.Zero || area.IsEmpty || current != area ||
                (foreground != target && (focusedAt >= 0 || foreground != editor && foreground != IntPtr.Zero)))
                Error = LostTarget;
            else if (elapsedMs >= 800)
                Error = held ? InputConflict : clipboardBusy ? ClipboardConflict :
                    "PoE2 did not take focus in time. Try Apply & reload again.";
            else if (foreground == target)
            {
                if (focusedAt < 0) focusedAt = elapsedMs;
                // Let the activation and the original click/key release finish.
                return elapsedMs - focusedAt >= 65 && !held && !clipboardBusy;
            }
            return false;
        }
    }

    // Once interrupted, a later return to the original window or clipboard
    // cannot revive this click. Only the initial publication may change the sequence.
    internal sealed class Guard
    {
        private readonly IntPtr target;
        private readonly Rectangle area;
        private readonly uint initial;
        private uint published;
        internal bool NeedsConfirmation { get; private set; }
        internal string Error { get; private set; }

        internal Guard(IntPtr target, Rectangle area, uint initial)
        {
            this.target = target;
            this.area = area;
            this.initial = initial;
        }

        internal bool Check(bool allowed, IntPtr foreground, Rectangle current, bool interrupted,
            long elapsedMs, uint sequence)
        {
            if (Error != null) return false;
            if (!allowed || target == IntPtr.Zero || target != foreground || area.IsEmpty || current != area)
                Error = LostTarget;
            else if (interrupted) Error = InputConflict;
            else if (elapsedMs >= 1000) Error = "Reload timed out. Check chat before continuing.";
            else if (initial == 0 || sequence == 0 || (published != 0 && sequence != published))
                Error = ClipboardConflict;
            else if (published == 0 && sequence != initial)
            {
                published = sequence;
                NeedsConfirmation = true;
            }
            return Error == null;
        }

        internal bool ConfirmDraft(string text, uint sequence)
        {
            if (Error == null && (published == 0 || sequence != published || text != Command))
                Error = ClipboardConflict;
            NeedsConfirmation = false;
            return Error == null;
        }
    }

    internal static async Task<string> SendAsync(IntPtr target, IntPtr editor, Action requestFocus,
        Action hideEditor, Func<bool> allowed)
    {
        Rectangle area;
        if (target == IntPtr.Zero || editor == IntPtr.Zero || !allowed() || GameWindows.Foreground != editor ||
            !GameWindows.TryGetGameArea(target, out area)) return LostTarget;
        if (Interlocked.CompareExchange(ref sending, 1, 0) != 0) return "A filter reload is already in progress.";
        try
        {
            bool interrupted = false;
            // Observe only physical activity during this one action. Ignore our
            // own injected keys and never store the user's keystrokes.
            using (var observer = new VendorDismissal(delegate { interrupted = true; }, delegate { interrupted = true; }))
            {
                observer.Start();
                if (!observer.Listening) return "Cannot monitor input safely. Reload the filter in PoE2 settings.";
                var handoff = new Handoff(editor, target, area);
                var timer = Stopwatch.StartNew();
                if (GameWindows.Foreground != editor || interrupted) return LostTarget;
                requestFocus();
                while (true)
                {
                    Rectangle bounds;
                    if (!allowed() || !GameWindows.TryGetGameArea(target, out bounds)) return LostTarget;
                    if (handoff.Ready(GameWindows.Foreground, bounds, interrupted, InputHeld(),
                        GetOpenClipboardWindow() != IntPtr.Zero, timer.ElapsedMilliseconds)) break;
                    if (handoff.Error != null) return handoff.Error;
                    await Task.Delay(15);
                }

                // The game is already foreground. Hiding an inactive editor
                // cannot choose a different next window for the user.
                hideEditor();
                timer.Restart();
                var guard = new Guard(target, area, GetClipboardSequenceNumber());
                Func<bool> ready = delegate
                {
                    Rectangle current = Rectangle.Empty;
                    bool active = allowed() && GameWindows.Foreground == target &&
                        GameWindows.TryGetGameArea(target, out current);
                    // PoE2 can still have the clipboard open for reading after
                    // Ctrl+V. A reader is not a change to the published command.
                    if (!guard.Check(active, GameWindows.Foreground, current, interrupted, timer.ElapsedMilliseconds,
                        GetClipboardSequenceNumber())) return false;
                    return !guard.NeedsConfirmation || ConfirmClipboard(guard);
                };
                if (!ready()) return guard.Error;
                if (InputHeld()) return InputConflict;
                string failure = await SellerChatSubmit.PasteDraftAsync(Command, ready);
                if (failure != null) return guard.Error ?? failure;

                // Let PoE2 process the paste before a single Enter. The same
                // guard runs inside both helpers before each input stage.
                await Task.Delay(80);
                while (GetOpenClipboardWindow() != IntPtr.Zero)
                {
                    if (!ready()) return guard.Error;
                    if (timer.ElapsedMilliseconds >= 800) return ClipboardConflict;
                    await Task.Delay(15);
                }
                if (!ready()) return guard.Error;
                if (InputHeld()) return InputConflict;
                if (!ConfirmClipboard(guard)) return guard.Error;
                failure = await SellerChatSubmit.PressEnterAsync(ready);
                return guard.Error ?? failure;
            }
        }
        catch (ExternalException) { return ClipboardConflict; }
        finally { Interlocked.Exchange(ref sending, 0); }
    }

    private static bool ConfirmClipboard(Guard guard)
    {
        return guard.ConfirmDraft(Clipboard.GetText(TextDataFormat.UnicodeText), GetClipboardSequenceNumber());
    }

    private static bool InputHeld()
    {
        // Wait for the initiating click or key to be released. Check again after Ctrl+V.
        for (int key = 1; key <= 0xFE; key++)
            if (VendorDismissal.IsKeyDown((Keys)key)) return true;
        return false;
    }

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    [DllImport("user32.dll")]
    private static extern IntPtr GetOpenClipboardWindow();
}
