using System;
using System.Drawing;

// One short refresh following a player's click while Ritual prices are visible.
// Retain the original visual matches, since a manual copy can change a label.
internal sealed class RitualReroll
{
    private readonly ExpeditionRow[] before;
    private ExpeditionRow[] candidate;

    public RitualReroll(ExpeditionRow[] before)
    {
        this.before = before;
    }

    public static bool OnButton(RitualGrid board, Point point)
    {
        if (board == null || !board.RerollAvailable || board.Bounds.IsEmpty)
            return false;
        var grid = board.Bounds;
        double x = (point.X - grid.Left) * 12.0 / grid.Width;
        double y = (grid.Top - point.Y) * 10.0 / grid.Height;
        return x >= .86 && x <= 2.16 && y >= .25 && y <= 1.55;
    }

    // Wait for two matching reads of the new board. A missing panel, the
    // old rewards and the empty transition between rolls all break the run.
    public bool Ready(ExpeditionRow[] rows)
    {
        if (rows == null || rows.Length == 0 || Same(before, rows))
        {
            candidate = null;
            return false;
        }
        bool settled = Same(candidate, rows);
        candidate = rows;
        return settled;
    }

    private static bool Same(ExpeditionRow[] a, ExpeditionRow[] b)
    {
        if (a == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
        {
            RitualItem first = a[i].Ritual, second = b[i].Ritual;
            if (first.Slot != second.Slot || first.Name != second.Name || first.Quantity != second.Quantity ||
                Math.Abs(a[i].Bounds.Width - b[i].Bounds.Width) > 3 ||
                Math.Abs(a[i].Bounds.Height - b[i].Bounds.Height) > 3)
                return false;
        }
        return true;
    }
}
