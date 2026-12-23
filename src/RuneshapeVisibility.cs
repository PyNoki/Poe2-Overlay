using System;
using System.Collections.Generic;
using System.Drawing;

// The parchment and rune frames repeat after a scroll. Remember a few
// ink and paper points from the reward labels instead of retaining a frame.
internal sealed class RuneshapeVisibility
{
    private struct Mark
    {
        internal Point Ink, Paper;
        internal byte Low, High;
    }

    private readonly List<Mark> marks = new List<Mark>();
    internal Rectangle Bounds { get; private set; }

    private RuneshapeVisibility() { }

    internal static RuneshapeVisibility Create(Bitmap frame, ExpeditionRow[] rows)
    {
        if (frame == null || rows == null) return null;
        var page = new RuneshapeVisibility();
        var area = new Rectangle(Point.Empty, frame.Size);
        foreach (var row in rows)
        {
            Rectangle box = row.Bounds;
            if (box.Width <= 0 || box.Height <= 0 || !area.Contains(box)) continue;
            // Even on narrow clients badges sit on the left. Wrapped labels
            // start below the engravings, regular labels are centered.
            bool wrapped = box.Height >= box.Width * .115;
            int top = box.Top + box.Height * (wrapped ? 58 : 22) / 100;
            int bottom = box.Top + box.Height * (wrapped ? 91 : 78) / 100;
            int step = Math.Max(1, (box.Width + 120) / 240);
            for (int column = 45; column < 99; column += 3)
            {
                int left = box.Left + box.Width * column / 100;
                int right = box.Left + box.Width * (column + 3) / 100;
                var mark = new Mark { Low = 255, Ink = new Point(left, top) };
                for (int y = top; y < bottom; y += step)
                for (int x = left; x < right; x += step)
                {
                    byte green = frame.GetPixel(x, y).G;
                    if (green < mark.Low) { mark.Low = green; mark.Ink = new Point(x, y); }
                    if (green > mark.High) { mark.High = green; mark.Paper = new Point(x, y); }
                }
                if (mark.High >= 130) page.marks.Add(mark);
            }
        }
        if (page.marks.Count == 0) return null;
        // Blank parchment alone can still tell us when an unreadable
        // page closes. Prefer distinct lettering as soon as it is present.
        if (page.marks.Exists(m => m.High - m.Low >= 65))
            page.marks.RemoveAll(m => m.High - m.Low < 65);
        foreach (Mark mark in page.marks)
        {
            var bounds = Rectangle.FromLTRB(Math.Min(mark.Ink.X, mark.Paper.X), Math.Min(mark.Ink.Y, mark.Paper.Y),
                Math.Max(mark.Ink.X, mark.Paper.X) + 1, Math.Max(mark.Ink.Y, mark.Paper.Y) + 1);
            page.Bounds = page.Bounds.IsEmpty ? bounds : Rectangle.Union(page.Bounds, bounds);
        }
        return page;
    }

    internal bool Matches(Bitmap patch)
    {
        if (patch == null || patch.Size != Bounds.Size) return false;
        int matches = 0;
        foreach (Mark mark in marks)
        {
            int ink = patch.GetPixel(mark.Ink.X - Bounds.X, mark.Ink.Y - Bounds.Y).G;
            int paper = patch.GetPixel(mark.Paper.X - Bounds.X, mark.Paper.Y - Bounds.Y).G;
            // The winner highlight can raise the green channel of black
            // lettering by 36. A pointer can cover part of one label.
            if (Math.Abs(ink - mark.Low) <= 42 && Math.Abs(paper - mark.High) <= 30)
                matches++;
        }
        return matches * 3 >= marks.Count * 2;
    }
}
