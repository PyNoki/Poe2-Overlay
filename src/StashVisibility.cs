using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

// Remember two colors per slot, never a frame. A tab change can leave the
// outer stash window in exactly the same place, so compare the slots inside it.
internal sealed class StashVisibility
{
    private struct Pixel
    {
        internal readonly int X, Y, Brightness;
        private readonly Color color;

        internal Pixel(Bitmap frame, int x, int y)
        {
            X = x;
            Y = y;
            color = frame.GetPixel(x, y);
            Brightness = color.R + color.G + color.B;
        }

        internal bool Matches(Bitmap patch, Rectangle bounds)
        {
            Color c = patch.GetPixel(X - bounds.X, Y - bounds.Y);
            // Top and stale items have a translucent fill (alpha 20).
            return Math.Abs(c.R - color.R) <= 22 && Math.Abs(c.G - color.G) <= 22 &&
                Math.Abs(c.B - color.B) <= 22;
        }
    }

    private struct Sample
    {
        internal Pixel Light, Dark;
        internal bool Artwork;
    }

    private readonly List<Sample> samples = new List<Sample>();
    internal Rectangle Bounds { get; private set; }

    private StashVisibility() { }

    internal static StashVisibility Create(Bitmap frame, StashGrid grid)
    {
        if (frame == null || grid == null || grid.Cells == null) return null;
        var tracking = new StashVisibility();
        var area = new Rectangle(Point.Empty, frame.Size);
        IEnumerable<Rectangle> cells = grid.Cells;
        // The gem reader lists occupied slots only. On a sparse page the
        // level titles at the left of each header are useful extra anchors.
        if (grid.Cells.Length < 8 && grid.GemHeaders != null)
            cells = cells.Concat(grid.GemHeaders.Distinct().Select(h =>
                new Rectangle(h.Left, h.Top, h.Width / 8, h.Height)));
        foreach (Rectangle cell in cells)
        {
            if (cell.Width <= 0 || cell.Height <= 0 || !area.Contains(cell)) continue;
            // Sample the upper artwork, clear of the borders, bottom price
            // badge and gem totals. Pick the two most contrasting points.
            Pixel light = new Pixel(frame, cell.Left + cell.Width / 2, cell.Top + cell.Height / 2), dark = light;
            for (int row = 2; row <= 5; row++)
            for (int col = 2; col <= 8; col++)
            {
                var p = new Pixel(frame, cell.Left + cell.Width * col / 10, cell.Top + cell.Height * row / 10);
                if (p.Brightness > light.Brightness) light = p;
                if (p.Brightness < dark.Brightness) dark = p;
            }
            // On sparse tabs a tooltip can cover every item. For dark
            // placeholders use the top metal rim as the bright point.
            bool artwork = light.Brightness >= 255;
            if (light.Brightness < 120)
            {
                for (int dy = 0; dy <= cell.Height / 34; dy++)
                for (int col = 3; col <= 7; col++)
                {
                    var p = new Pixel(frame, cell.Left + cell.Width * col / 10, cell.Top + dy);
                    if (p.Brightness > light.Brightness) light = p;
                }
            }
            if (light.Brightness < 120) continue;
            var pair = Rectangle.FromLTRB(Math.Min(light.X, dark.X), Math.Min(light.Y, dark.Y),
                Math.Max(light.X, dark.X) + 1, Math.Max(light.Y, dark.Y) + 1);
            tracking.Bounds = tracking.samples.Count == 0 ? pair : Rectangle.Union(tracking.Bounds, pair);
            tracking.samples.Add(new Sample { Light = light, Dark = dark, Artwork = artwork });
        }
        return tracking.samples.Count == 0 ? null : tracking;
    }

    internal bool Matches(Bitmap patch)
    {
        if (patch == null || patch.Size != Bounds.Size) return false;
        int present = 0, bright = 0, visible = 0;
        foreach (Sample sample in samples)
        {
            if (sample.Artwork) bright++;
            if (sample.Light.Matches(patch, Bounds) && sample.Dark.Matches(patch, Bounds))
            {
                present++;
                if (sample.Artwork) visible++;
            }
        }
        // Allow a pointer, an item tooltip or the summary card to cover
        // part of the grid. On well-stocked tabs, matching only the dim
        // placeholders is not enough to keep the old prices.
        return present * 5 >= samples.Count * 2 && (bright < 8 || visible * 6 >= bright);
    }
}
