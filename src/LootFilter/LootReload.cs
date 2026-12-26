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
    private const string LostTarget = "Reload cancelled. Check chat and keep the same PoE2 window focused.";
    private const string InputConflict = "Reload cancelled by other input. Check chat and release held keys.";
    private const string ClipboardConflict = "Clipboard busy or changed. Check chat before continuing.";
    private static int sending;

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

    internal static async Task<string> SendAsync(IntPtr target, Func<bool> allowed)
    {
        Rectangle area;
        if (target == IntPtr.Zero || allowed == null || !allowed() || GameWindows.Foreground != target ||
            !GameWindows.TryGetGameArea(target, out area)) return LostTarget;
        if (Interlocked.CompareExchange(ref sending, 1, 0) != 0) return "A filter reload is already in progress.";
        try
        {
            var timer = Stopwatch.StartNew();
            var guard = new Guard(target, area, GetClipboardSequenceNumber());
            bool interrupted = false;
            // Observe only physical activity during this one action. Ignore our
            // own injected keys and never store the user's keystrokes.
            using (var observer = new VendorDismissal(delegate { interrupted = true; }, delegate { interrupted = true; }))
            {
                observer.Start();
                if (!observer.Listening) return "Cannot monitor input safely. Reload the filter in PoE2 settings.";
                if (InputHeld()) return InputConflict;
                Func<bool> ready = delegate
                {
                    Rectangle current = Rectangle.Empty;
                    bool active = allowed() && GameWindows.Foreground == target &&
                        GameWindows.TryGetGameArea(target, out current);
                    if (!guard.Check(active, GameWindows.Foreground, current, interrupted, timer.ElapsedMilliseconds,
                        GetOpenClipboardWindow() == IntPtr.Zero ? GetClipboardSequenceNumber() : 0)) return false;
                    return !guard.NeedsConfirmation || ConfirmClipboard(guard);
                };
                if (!ready()) return guard.Error;
                string failure = await SellerChatSubmit.PasteDraftAsync(Command, ready);
                if (failure != null) return guard.Error ?? failure;

                // Let PoE2 process the paste before a single Enter. The same
                // guard runs inside both helpers before each input stage.
                await Task.Delay(80);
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
        // Check once before opening chat and again after the paste has released Ctrl.
        for (int key = 1; key <= 0xFE; key++)
            if (VendorDismissal.IsKeyDown((Keys)key)) return true;
        return false;
    }

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    [DllImport("user32.dll")]
    private static extern IntPtr GetOpenClipboardWindow();
}
