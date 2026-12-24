using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Currency and Essence both have a large crafting well and two matching
// blocks of slots on the first row. Their spacing identifies the layout.
// Confirm the rest of the slots before returning anything for pricing.
internal static class ExtraStashGrid
{
    internal static readonly Point[] Currency = CurrencySlots();
    private static readonly Point[] Essence = EssenceSlots();

    // Slot order is shared with the item catalogue. Fixed slots are grouped
    // by section in reading order. Free storage always comes last.
    private static void Add(List<Point> slots, int[] columns, params int[] rows)
    {
        foreach (int y in rows)
            foreach (int x in columns)
                slots.Add(new Point(x, y));
    }

    private static Point[] CurrencySlots()
    {
        var slots = new List<Point>();
        Add(slots, new[] { 91, 168, 245 }, 158, 243, 328, 413, 498);
        Add(slots, new[] { 346, 431, 516 }, 158, 243);
        Add(slots, new[] { 388, 473 }, 328);
        Add(slots, new[] { 618, 695, 771 }, 158);
        Add(slots, new[] { 771 }, 243);
        Add(slots, new[] { 601, 686, 771 }, 353);
        Add(slots, new[] { 686, 771 }, 438);
        Add(slots, new[] { 771 }, 549);
        Add(slots, new[] { 303, 388, 473, 558 }, 659);
        Add(slots, new[] { 201, 278, 354, 431, 507, 583, 660 }, 753, 830);
        return slots.ToArray();
    }

    private static Point[] EssenceSlots()
    {
        var slots = new List<Point>();
        Add(slots, new[] { 83, 152, 221, 291 }, 50, 126, 203, 279, 356, 432, 509, 585, 662, 738);
        Add(slots, new[] { 537, 605, 674, 745 }, 50, 126, 203, 279, 356, 432, 509, 585, 662);
        Add(slots, new[] { 380, 449 }, 585, 662, 738);
        Add(slots, new[] { 380, 449 }, 356, 432);
        return slots.ToArray();
    }

    internal static StashGrid Find(Bitmap frame)
    {
        if (frame == null)
            throw new ArgumentNullException("frame");
        if (Math.Min(frame.Width, frame.Height) < 300)
            return null;
        return new Detector(frame).Find();
    }

    private sealed class Detector
    {
        private readonly int width, height;
        private readonly byte[] bronze;
        private double best;
        private StashGrid result;

        internal Detector(Bitmap image)
        {
            width = image.Width;
            height = image.Height;
            bronze = new byte[width * height];
            var bits = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                var line = new byte[width * 3];
                for (int y = 0; y < height; ++y)
                {
                    Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), line, 0, line.Length);
                    for (int p = 0, i = y * width; p < line.Length; p += 3, i++)
                    {
                        int b = line[p], g = line[p + 1], r = line[p + 2];
                        if (r >= 38 && r <= 185 && r >= g + 3 && g >= b + 4 &&
                            5 * r >= 6 * b && 2 * r < 5 * b && 2 * r < 3 * g)
                            bronze[i] = (byte)r;
                    }
                }
            }
            finally { image.UnlockBits(bits); }
        }

        internal StashGrid Find()
        {
            // Join the small gaps between adjacent frames in each block.
            // The larger gap between groups stays open.
            var starts = new int[width / 75 + 1];
            var lengths = new int[starts.Length];
            for (int y = 0; y <= height - 250; y++)
            {
                int first = -1, last = -1, count = 0;
                for (int x = 0, p = y * width; x < width; x++, p++)
                {
                    if (bronze[p] != 0)
                    {
                        if (first < 0)
                            first = x;
                        last = x;
                    }
                    else if (first >= 0 && x - last > 10)
                    {
                        if (last - first >= 75)
                        {
                            starts[count] = first;
                            lengths[count++] = last - first + 1;
                        }
                        first = -1;
                    }
                }
                for (int a = 0; a < count - 1; a++)
                for (int b = a + 1; b < count; b++)
                {
                    int span = starts[b] - starts[a];
                    if (span < 170 || Math.Abs(lengths[a] - lengths[b]) > 5)
                        continue;
                    bool currency = lengths[a] < span * .52;
                    double scale = span / (currency ? 527.0 : 454.0);
                    if (scale < .38 || Math.Abs(lengths[a] - (currency ? 230 : 277) * scale) > 6)
                        continue;
                    Check(currency, starts[a], y, scale, false);
                    Check(currency, starts[a], y, scale, true);
                }
            }
            // With the updated currency artwork these two top blocks blend
            // into the background. Reuse the rim map for the lower anchors.
            return result ?? SpecialStashGrid.Find(bronze, width, height);
        }

        private static int Scale(int n, double s)
        {
            return (int)Math.Round(n * s);
        }

        // Return the strength of a short bronze line near a predicted rim.
        private int Rim(int x, int y, int radius, int step)
        {
            int bestLine = 0;
            for (int d = -radius; d <= radius; d++)
            {
                int p = (y + d) * width + x;
                int value = Math.Min(100, (bronze[p-step] + bronze[p] + bronze[p+step]) / 3);
                bestLine = Math.Max(bestLine, value - Math.Abs(d) * 6);
            }
            return bestLine;
        }

        private void Check(bool currency, int start, int y, double s, bool lower)
        {
            int left = start - Scale(currency ? (lower ? 55 : 53) : (lower ? 51 : 49), s);
            int top = y - Scale(currency ? (lower ? 193 : 121) : (lower ? 81 : 17), s);
            int panelX = left + Scale(currency ? 29 : 12, s);
            int panelY = top + Scale(currency ? 87 : -9, s);
            int side = Scale(801, s);
            int slack = Scale(20, s);
            if (panelX < -slack || panelY < -slack || panelX + side > width + slack || panelY + side > height + slack)
                return;

            int radius = 2 + Scale(2, s), step = Scale(12, s);
            int middle = left + Scale(currency ? 431 : 415, s);
            int upper = top + Scale(currency ? 389 : 69, s);
            int lowerEdge = top + Scale(currency ? 597 : 311, s);
            int craft = Rim(middle, upper, radius, step) + Rim(middle, lowerEdge, radius, step);
            if (craft < 30)
                return;

            Point[] slots = currency ? Currency : Essence;
            int half = currency ? 38 : 34;
            int count = 0, quality = 0, background = 0;
            foreach (Point c in slots)
            {
                int x = left + Scale(c.X, s);
                int yy = top + Scale(c.Y - half + 1, s);
                if (yy < radius || yy + radius >= height)
                    return;
                int value = Rim(x, yy, radius, step);
                int inside = (yy + Scale(8, s)) * width + x;
                if (bronze[inside - step] > 0 || bronze[inside + step] > 0)
                    background++;
                if (value > 20)
                    count++;
                quality += value;
            }
            if (count * 4 < slots.Length * 3 || background * 3 > slots.Length)
                return;
            double score = (double)quality / slots.Length + craft * .05;
            if (score <= best)
                return;

            var cells = new Rectangle[slots.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                int x = slots[i].X, cy = slots[i].Y;
                cells[i] = Rectangle.FromLTRB(left + Scale(x - half, s), top + Scale(cy - half, s),
                    left + Scale(x + half, s), top + Scale(cy + half, s));
                if (cells[i].Left < 0 || cells[i].Top < 0 || cells[i].Right > width || cells[i].Bottom > height)
                    return;
            }
            best = score;
            var bounds = Rectangle.Intersect(new Rectangle(0, 0, width, height), new Rectangle(panelX, panelY, side, side));
            result = new StashGrid { Cells = cells, Bounds = bounds, Kind = currency ? "Currency" : "Essence" };
        }
    }
}
