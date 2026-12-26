using System;
using System.Drawing;

// Pure state checks only. No hooks, key events, real windows or clipboard access.
internal static class LootReloadTest
{
    private static readonly IntPtr Target = new IntPtr(53);
    private static readonly IntPtr Editor = new IntPtr(64);
    private static readonly Rectangle Client = new Rectangle(-1920, 20, 1920, 1080);

    private static void Check(bool result, string reason)
    {
        if (!result) throw new InvalidOperationException("Filter reload: " + reason);
    }

    private static LootReload.Guard Pasted()
    {
        var guard = new LootReload.Guard(Target, Client, 10);
        Check(guard.Check(true, Target, Client, false, 0, 10) && !guard.NeedsConfirmation,
            "initial clipboard sequence");
        Check(guard.Check(true, Target, Client, false, 15, 17) && guard.NeedsConfirmation,
            "first clipboard change needs confirmation");
        Check(guard.ConfirmDraft("/reloaditemfilter", 17) && !guard.NeedsConfirmation,
            "only the fixed command may be pasted");
        return guard;
    }

    private static void FocusTransfer()
    {
        // Each new click may arrive before the game processes activation.
        // The previous click's focus, elapsed time and clipboard never carry over.
        foreach (int delay in new[] { 30, 180, 400, 75 })
        {
            var handoff = new LootReload.Handoff(Editor, Target, Client);
            Check(!handoff.Ready(Editor, Client, false, false, false, 0) &&
                !handoff.Ready(IntPtr.Zero, Client, false, false, false, 15) &&
                !handoff.Ready(Target, Client, false, false, false, delay) &&
                !handoff.Ready(Target, Client, false, true, false, delay + 70) &&
                !handoff.Ready(Target, Client, false, false, true, delay + 90) &&
                handoff.Ready(Target, Client, false, false, false, delay + 110) && handoff.Error == null,
                "wait through activation, key release and a brief clipboard reader");
        }

        var wrong = new LootReload.Handoff(Editor, Target, Client);
        Check(!wrong.Ready(new IntPtr(93), Client, false, false, false, 30) && wrong.Error != null &&
            !wrong.Ready(Target, Client, false, false, false, 150), "never follow focus through another app");
        var lost = new LootReload.Handoff(Editor, Target, Client);
        Check(!lost.Ready(Target, Client, false, false, false, 30) &&
            !lost.Ready(Editor, Client, false, false, false, 60) && lost.Error != null,
            "losing game focus during handoff stops this click");
        var expired = new LootReload.Handoff(Editor, Target, Client);
        Check(!expired.Ready(Editor, Client, false, false, false, 800) && expired.Error != null,
            "bounded wait when activation is denied");
        var cancelled = new LootReload.Handoff(Editor, Target, Client);
        Check(!cancelled.Ready(Editor, Client, true, false, false, 40) && cancelled.Error != null,
            "fresh physical input cancels before opening chat");
        var moved = new LootReload.Handoff(Editor, Target, Client);
        Check(!moved.Ready(Target, Rectangle.Empty, false, false, false, 20) && moved.Error != null,
            "missing or changed game area");
    }

    internal static void Run()
    {
        FocusTransfer();
        var guard = Pasted();
        Check(guard.Check(true, Target, Client, false, 130, 17) && guard.ConfirmDraft("/reloaditemfilter", 17) &&
            guard.Check(true, Target, Client, false, 220, 17) && guard.Error == null, "normal submission");
        Check(!guard.Check(true, new IntPtr(54), Client, false, 230, 17) &&
            !guard.Check(true, Target, Client, false, 240, 17) && !String.IsNullOrEmpty(guard.Error),
            "returning to the game cannot resume an interrupted command");
        var moved = Client;
        moved.Offset(10, 0);
        Check(!Pasted().Check(true, Target, moved, false, 50, 17), "game moved");
        Check(!Pasted().Check(false, Target, Client, false, 50, 17), "caller withdrew permission");
        Check(!Pasted().Check(true, Target, Client, true, 50, 17), "physical input");
        Check(!Pasted().Check(true, Target, Client, false, 1000, 17), "stale command");
        Check(!Pasted().Check(true, Target, Client, false, 50, 0), "busy clipboard");
        Check(!Pasted().Check(true, Target, Client, false, 50, 18), "clipboard replaced after paste");
        Check(!Pasted().ConfirmDraft("/reloaditemfilter", 18), "changed sequence while reading");
        Check(!Pasted().ConfirmDraft("/reloaditemfilter\n/trade 1", 17), "extra line");
        Check(!new LootReload.Guard(Target, Client, 17).ConfirmDraft("/reloaditemfilter", 17),
            "old clipboard command cannot stand in for a fresh paste");
        Console.WriteLine("PASS  Repeated reload focus transfer, interruptions and command verification.");
    }
}
