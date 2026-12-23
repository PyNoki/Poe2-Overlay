using System.Drawing;

// Track sequence numbers, never clipboard contents. Only active while a
// verifiable grid is visible. A hook or a configured key gets first claim.
internal enum CopySource { Game, Unknown, Other }
internal enum CopySignal { None, Chord, GameCopy, Moved, Foreign, Unattributed }

internal sealed class SlotCopyWatch
{
    internal bool Active { get; private set; }
    internal bool Attempted { get; private set; }
    private uint sequence;
    private Rectangle previousSlot;
    private bool pending, held;

    internal void Arm(uint current, bool chord)
    {
        sequence = current;
        pending = false;
        Attempted = false;
        held = chord;
        previousSlot = Rectangle.Empty;
        Active = true;
    }

    internal void Stop()
    {
        Active = pending = held = false;
        previousSlot = Rectangle.Empty;
        sequence = 0;
    }

    internal void Claim()
    {
        Attempted = true;
        pending = true;
        held = true;
    }

    internal void Finish(uint current)
    {
        if (!pending) return;
        pending = false;
        sequence = current;
    }

    internal bool Changed(uint current)
    {
        return Active && !pending && current != 0 && current != sequence;
    }

    internal CopySignal Poll(uint current, Rectangle slot, bool chord, bool alt, CopySource source)
    {
        if (!Active) return CopySignal.None;
        bool pressed = chord && !held;
        held = chord;
        bool changed = Changed(current) && sequence != 0;
        bool same = !slot.IsEmpty && previousSlot == slot;
        previousSlot = slot;
        // Consume even rejected changes so moving onto another slot cannot
        // resurrect a copy made somewhere else.
        if (current != 0) sequence = current;
        if (pending) return CopySignal.None;
        // Rejected clipboard changes still count for the timeout diagnostic.
        if (pressed || (changed && !slot.IsEmpty)) Attempted = true;
        if (!changed || alt || slot.IsEmpty)
            return pressed ? CopySignal.Chord : CopySignal.None;
        if (source == CopySource.Other) return CopySignal.Foreign;
        if (!same) return CopySignal.Moved;
        if (source == CopySource.Game || pressed) return CopySignal.GameCopy;
        return CopySignal.Unattributed;
    }

    internal static bool AlreadyCopied(CopySignal signal)
    {
        return signal == CopySignal.GameCopy || signal == CopySignal.Unattributed;
    }

    internal static bool Accepts(uint baseline, uint current, CopySignal signal)
    {
        // A key callback precedes the copy. A backup observation can arrive
        // after the copy, in which case only that exact revision is eligible.
        return baseline != 0 && current != 0 && (AlreadyCopied(signal) ? current == baseline : current != baseline);
    }
}
