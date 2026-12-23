using System;
using System.Collections.Generic;
using System.Drawing;

// A tooltip can hide the Tribute header and a reroll can leave the grid in
// exactly the same place. Check both the bronze grid seams and the rewards.
internal sealed class RitualVisibility
{
    private struct Seam
    {
        internal int X, Y, Red;
    }

    private struct Artwork
    {
        internal int X, Y;
        internal Color Color;
    }

    private readonly List<Seam> vertical = new List<Seam>(), horizontal = new List<Seam>();
    private readonly List<Artwork> items = new List<Artwork>();
    internal Rectangle Bounds { get; private set; }

    private RitualVisibility() { }

    internal static RitualVisibility Create(Bitmap screen, RitualGrid board)
    {
        if (screen == null || board == null) return null;
        Rectangle grid = board.Bounds;
        int rows = board.RowCount;
        if (grid.Width < 12 * 12 || grid.Height < rows * 12 ||
            !new Rectangle(Point.Empty, screen.Size).Contains(grid)) return null;

        var tracking = new RitualVisibility { Bounds = grid };
        for (int y = 0; y < rows; y++)
        for (int x = 0; x < 12; x++)
        {
            int left = grid.Left + (x * grid.Width + 6) / 12;
            int top = grid.Top + (y * grid.Height + rows / 2) / rows;
            if (x > 0) FindSeam(screen, tracking.vertical, left, top + grid.Height / (3 * rows), 1, 0);
            if (y > 0) FindSeam(screen, tracking.horizontal, left + grid.Width / 24, top, 0, 1);
        }
        if (board.Items != null)
            foreach (Rectangle item in board.Items)
                if (grid.Contains(item) && item.Width > 0 && item.Height > 0)
                    tracking.SampleItem(screen, item);
        return tracking.vertical.Count + tracking.horizontal.Count >= 8 || tracking.items.Count >= 4 ? tracking : null;
    }

    private static void FindSeam(Bitmap screen, List<Seam> seams, int x, int y, int dx, int dy)
    {
        // As in RitualGrid.FitGrid, locate a bronze line between darker cells.
        // Keep one point per segment, allowing for the rounded grid pitch.
        int best = 0;
        Seam sample = new Seam();
        for (int i = -2; i <= 2; i++)
        {
            int u = x + dx * i, v = y + dy * i;
            Color c = screen.GetPixel(u, v);
            if (c.R < 12 || c.R > 125 || c.G > c.R + 2 || c.G * 2 < c.R || c.B > c.G + 17) continue;
            int contrast = c.R - Math.Max(screen.GetPixel(u - dx * 3, v - dy * 3).R,
                screen.GetPixel(u + dx * 3, v + dy * 3).R);
            if (contrast < 6 || contrast <= best) continue;
            best = contrast;
            sample = new Seam { X = u, Y = v, Red = c.R };
        }
        if (best > 0) seams.Add(sample);
    }

    private void SampleItem(Bitmap screen, Rectangle item)
    {
        // Avoid the stack count, borders and price badge. Only use distinctive
        // artwork, since empty dark pixels often survive a reroll.
        int best = 0;
        Artwork sample = new Artwork();
        for (int y = 2; y <= 5; y++)
        for (int x = 2; x <= 8; x++)
        {
            int u = item.Left + item.Width * x / 10, v = item.Top + item.Height * y / 10;
            Color c = screen.GetPixel(u, v);
            int brightness = c.R + c.G + c.B;
            if (brightness <= best) continue;
            best = brightness;
            sample = new Artwork { X = u, Y = v, Color = c };
        }
        if (best >= 150) items.Add(sample);
    }

    private int CountSeams(Bitmap patch, List<Seam> seams, int dx, int dy)
    {
        int found = 0;
        foreach (Seam s in seams)
        {
            int x = s.X - Bounds.Left, y = s.Y - Bounds.Top;
            int red = patch.GetPixel(x, y).R;
            if (Math.Abs(red - s.Red) <= 14 &&
                red >= patch.GetPixel(x - dx * 3, y - dy * 3).R + 4 &&
                red >= patch.GetPixel(x + dx * 3, y + dy * 3).R + 4)
                found++;
        }
        return found;
    }

    internal bool Matches(Bitmap patch)
    {
        if (patch == null || patch.Size != Bounds.Size) return false;
        int present = 0, close = 0;
        foreach (Artwork item in items)
        {
            Color c = patch.GetPixel(item.X - Bounds.X, item.Y - Bounds.Y);
            // Normal highlights have alpha 17, the best reward uses alpha 37.
            int delta = Math.Max(Math.Abs(c.R - item.Color.R),
                Math.Max(Math.Abs(c.G - item.Color.G), Math.Abs(c.B - item.Color.B)));
            if (delta <= 18) close++;
            if (delta <= 38) present++;
        }
        // On a busy board with very few exposed seams, rely on a larger
        // fraction of matching artwork. Never keep a panel on dark space alone.
        if (vertical.Count + horizontal.Count < 8) return close * 2 >= items.Count;
        if (items.Count >= 3 && present * 5 < items.Count) return false;
        int v = CountSeams(patch, vertical, 1, 0), h = CountSeams(patch, horizontal, 0, 1);
        // On a full board, highlighting most rewards paints over the seams
        // in both directions. Require strong agreement on the icons instead.
        if (items.Count >= 24 && close * 2 >= items.Count &&
            v * 3 < vertical.Count && h * 3 < horizontal.Count) return true;
        // A tooltip or summary can cover much of the board. A shift on just
        // one axis still has to break the match.
        return (vertical.Count < 8 || v * 4 >= vertical.Count) &&
            (horizontal.Count < 8 || h * 4 >= horizontal.Count) &&
            (v + h) * 3 >= vertical.Count + horizontal.Count;
    }
}
