using System;
using System.Drawing;

internal static class SlotCopyTest
{
    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("Slot copy fallback: " + reason);
    }

    // Simulate observations, without opening or modifying the system clipboard.
    internal static void Run()
    {
        var watch = new SlotCopyWatch();
        var a = new Rectangle(210, 141, 42, 42);
        var b = new Rectangle(166, 141, 42, 42);
        Check(watch.Poll(20, a, true, false, CopySource.Game) == CopySignal.None, "inactive grid");
        watch.Arm(20, false);
        Check(!watch.Attempted && watch.Poll(20, a, false, false, CopySource.Game) == CopySignal.None,
            "reused an item copied before the scan");
        Check(watch.Poll(21, a, false, false, CopySource.Game) == CopySignal.GameCopy,
            "missed fresh game copy without a keyboard callback");
        watch.Claim();
        Check(watch.Attempted && watch.Poll(21, a, true, false, CopySource.Game) == CopySignal.None,
            "claimed the same action twice");
        watch.Finish(21);
        Check(watch.Poll(21, a, true, false, CopySource.Game) == CopySignal.None, "repeated a held chord");
        watch.Poll(21, a, false, false, CopySource.Unknown);
        Check(watch.Poll(21, a, true, false, CopySource.Unknown) == CopySignal.Chord, "missed key before copy");
        watch.Claim();
        Check(watch.Poll(22, a, true, false, CopySource.Game) == CopySignal.None, "duplicate while waiting");
        watch.Finish(22);
        watch.Poll(22, a, false, false, CopySource.Unknown);
        watch.Claim(); // Direct keyboard callback or a configured Verify key.
        watch.Finish(23);
        watch.Finish(24); // A late completion must not consume the next copy.
        Check(watch.Poll(24, a, false, false, CopySource.Game) == CopySignal.GameCopy,
            "lost a new copy after a direct verification");
        Check(watch.Poll(25, b, false, false, CopySource.Game) == CopySignal.Moved, "crossed a slot boundary");
        Check(watch.Poll(25, b, false, false, CopySource.Game) == CopySignal.None, "retried rejected copy");
        Check(watch.Poll(26, Rectangle.Empty, false, false, CopySource.Game) == CopySignal.None &&
            watch.Poll(26, a, false, false, CopySource.Game) == CopySignal.None, "picked up a copy made off the grid");
        Check(watch.Poll(27, a, false, false, CopySource.Unknown) == CopySignal.Unattributed, "unknown writer");
        Check(watch.Poll(28, a, true, false, CopySource.Unknown) == CopySignal.GameCopy, "explicit copy with no owner");
        watch.Poll(28, a, false, false, CopySource.Unknown);
        Check(watch.Poll(29, a, true, false, CopySource.Other) == CopySignal.Foreign, "foreign writer");
        watch.Poll(29, a, false, false, CopySource.Unknown);
        Check(watch.Poll(30, a, true, true, CopySource.Game) == CopySignal.Chord, "bypassed Alt warning");
        watch.Stop();
        Check(!watch.Active && !watch.Changed(31), "tracked after focus loss");
        watch.Arm(31, true);
        Check(watch.Poll(31, a, true, false, CopySource.Game) == CopySignal.None && !watch.Attempted, "reused held input");
        foreach (var signal in new[] { CopySignal.None, CopySignal.Chord })
            Check(!SlotCopyWatch.Accepts(0, 31, signal) && !SlotCopyWatch.Accepts(31, 31, signal) &&
                !SlotCopyWatch.Accepts(31, 0, signal) && SlotCopyWatch.Accepts(31, 32, signal), "key-first revision guard");
        foreach (var signal in new[] { CopySignal.GameCopy, CopySignal.Unattributed })
            Check(SlotCopyWatch.Accepts(32, 32, signal) && !SlotCopyWatch.Accepts(32, 33, signal) &&
                !SlotCopyWatch.Accepts(0, 0, signal), "already copied revision guard");

        watch.Arm(60, false);
        watch.Poll(60, a, false, false, CopySource.Unknown);
        Check(watch.Poll(61, a, false, false, CopySource.Unknown) == CopySignal.Unattributed &&
            watch.Attempted, "ownerless change led to a misleading timeout");
        watch.Claim();
        watch.Finish(61);
        Check(watch.Poll(61, a, false, false, CopySource.Unknown) == CopySignal.None &&
            watch.Poll(62, b, false, false, CopySource.Unknown) == CopySignal.Moved &&
            watch.Poll(63, b, false, false, CopySource.Other) == CopySignal.Foreign,
            "repeated, misplaced or foreign copy entered the fallback");

        var board = new Rectangle(13, 8, 497, 211);
        Check(RitualItem.CellAt(board, new Point(13, 8), 5) == new Rectangle(13, 8, 41, 42) &&
            RitualItem.CellAt(board, new Point(54, 50), 5) == new Rectangle(54, 50, 42, 42) &&
            RitualItem.CellAt(board, new Point(510, 50), 5).IsEmpty, "manual grid slot boundaries");
    }
}
