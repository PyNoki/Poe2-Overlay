using System;
using System.Collections.Generic;
using System.Drawing;

// These tabs have different artwork and fixed storage positions, but share
// a wide row of framed slots near the bottom. Fit the pitch there, then
// require the other rows to match before using their positions as identities.
internal static class SpecialStashGrid
{
    private sealed class Layout
    {
        internal readonly string Kind;
        internal readonly Point Panel;
        internal readonly int AnchorCount, TrailingSlots;
        internal readonly List<Rectangle> Slots = new List<Rectangle>();
        internal readonly List<Rectangle> Gaps = new List<Rectangle>();

        internal Layout(string kind, int x, int y, int anchorCount, int trailingSlots = 0)
        {
            Kind = kind;
            Panel = new Point(x, y);
            AnchorCount = anchorCount;
            TrailingSlots = trailingSlots;
        }

        internal void Row(int y, params int[] columns)
        {
            foreach (int x in columns) Slots.Add(new Rectangle(x - 38, y - 38, 76, 76));
        }

        internal void Gap(int y, params int[] columns)
        {
            foreach (int x in columns) Gaps.Add(new Rectangle(x - 38, y - 38, 76, 76));
        }
    }

    // Reference positions at an 801 px panel size, in storage order. The
    // three unmarked central Delirium crafting wells are not inventory.
    private static Layout[] Layouts()
    {
        var deli = new Layout("Delirium", 13, 97, 6);
        deli.Row(207, 365, 468);
        deli.Row(292, 415);
        foreach (int y in new[] { 385, 576 })
        {
            deli.Row(y, 134, 219, 304, 525, 610, 696);
            deli.Row(y + 85, 176, 261, 568, 653);
        }
        deli.Row(771, 152, 239, 327, 499, 587, 674);

        var breach = new Layout("Catalysts", -24, 60, 7);
        breach.Row(227, 333, 418);
        breach.Slots.Add(new Rectangle(304, 274, 144, 144));
        foreach (int y in new[] { 489, 685 })
        {
            breach.Row(y, 163, 248, 333, 418, 503, 588);
            breach.Row(y + 85, 121, 206, 291, 376, 461, 546, 631);
        }

        var abyss = new Layout("Abyss", -3, 125, 8);
        abyss.Row(235, 397);
        abyss.Row(361, 397);
        abyss.Row(445, 314, 397, 480);
        abyss.Row(528, 273, 356, 439, 522);
        abyss.Row(611, 314, 397, 480);
        abyss.Row(694, 397);
        abyss.Row(819, 106, 189, 273, 356, 439, 523, 606, 689);
        abyss.Gap(235, 106, 189, 273, 523, 606, 689);

        var omens = new Layout("Omens", 12, 117, 7);
        omens.Row(187, 285);
        omens.Slots.Add(new Rectangle(340, 149, 144, 76));
        omens.Row(187, 539);
        omens.Row(315, 285, 468, 545);
        omens.Row(425, 165, 242, 319, 429, 506, 582);
        omens.Row(502, 204, 281, 429, 506, 582, 659);
        omens.Row(612, 187, 264, 374, 451, 561, 638);
        omens.Row(723, 187, 264);
        omens.Row(850, 165, 242, 319, 429, 506, 582, 659);

        // Use the wider rows above the short final groups for a more
        // precise scale. The subtab buttons may be outside the capture.
        var idols = new Layout("Idols", 8, 35, 7, 3);
        idols.Row(196, 112, 197, 282, 367, 452, 537, 622, 707);
        foreach (int y in new[] { 298, 443, 587 })
            idols.Row(y, 154, 239, 324, 409, 494, 579, 664);
        idols.Row(732, 324, 409, 494);

        var cores = new Layout("Soul Cores", -8, 1, 7, 10);
        foreach (int y in new[] { 145, 230, 341 })
            cores.Row(y, 96, 181, 266, 351, 436, 521, 606, 691);
        foreach (int y in new[] { 426, 537 })
            cores.Row(y, 138, 223, 308, 393, 478, 563, 648);
        cores.Row(622, 181, 266, 351, 436, 521, 606);
        cores.Row(732, 266, 351, 436, 521);

        var kalguuran = new Layout("Kalguuran Runes", 2, -60, 8);
        int[] full = { 63, 148, 233, 318, 403, 488, 573, 658, 743 };
        kalguuran.Row(71, full);
        kalguuran.Row(156, 63, 148, 233, 318, 403, 488, 616, 701);
        kalguuran.Row(250, full);
        kalguuran.Row(335, 63, 148, 233, 318, 403, 488, 573);
        kalguuran.Row(420, full);
        kalguuran.Row(505, 63, 148, 233, 318);
        kalguuran.Gap(505, 403, 488, 573, 658, 743);
        kalguuran.Row(598, 148, 233, 318, 403, 488, 573, 658);
        // Aldur's Legacy sits one slot beyond the seven adjacent frames.
        kalguuran.Row(684, 63, 148, 233, 318, 403, 488, 573, 743);
        kalguuran.Gap(684, 658);

        // The textured Currency background can merge the old upper-row
        // anchors. Its free-storage row remains distinct.
        var currency = new Layout("Currency", 29, 87, 7);
        foreach (Point slot in ExtraStashGrid.Currency) currency.Row(slot.Y, slot.X);
        return new[] { deli, breach, abyss, omens, currency, idols, cores, kalguuran };
    }

    private static readonly Layout[] Tabs = Layouts();

    internal static StashGrid Find(byte[] bronze, int width, int height)
    {
        var centers = new double[width / 18 + 1];
        var lengths = new int[centers.Length];
        StashGrid result = null;
        int best = 0;
        for (int y = 180; y < height; y++)
        {
            int begin = -1, count = 0;
            for (int x = 0, p = y * width; x < width; x++, p++)
            {
                if (bronze[p] >= 50)
                {
                    if (begin < 0) begin = x;
                }
                else if (begin >= 0)
                {
                    if (x - begin >= 18)
                    {
                        centers[count] = (begin + x) * .5;
                        lengths[count++] = x - begin;
                    }
                    begin = -1;
                }
            }
            for (int a = 0; a + 3 < count; a++)
            for (int b = a + 3; b < count; b++)
            {
                double span = centers[b] - centers[a];
                if (span > lengths[a] * 12) break;
                if (span < 120 || Math.Abs(lengths[b] - lengths[a]) > 5 || lengths[a] > span * .23)
                    continue;
                // Allow a pointer to cover either end of the anchor row.
                foreach (Layout tab in Tabs)
                for (int missing = 0; missing <= 2; missing++)
                {
                    int end = tab.Slots.Count - tab.TrailingSlots;
                    int first = end - tab.AnchorCount + (missing == 1 ? 1 : 0);
                    int last = end - 1 - (missing == 2 ? 1 : 0);
                    Rectangle start = tab.Slots[first];
                    double scale = span / (tab.Slots[last].X - start.X);
                    // At low resolution the lower edge may disappear. Require
                    // the full span in that case to avoid fitting a regular grid.
                    if (scale < .36 || (missing != 0 && scale < .55) || scale * 710 > Math.Min(width, height) ||
                        lengths[a] < 53 * scale || lengths[a] > 84 * scale) continue;
                    double left = centers[a] - (start.X + 38) * scale;
                    double top = y - (start.Y + 2) * scale;
                    int score = Check(bronze, width, height, tab, left, top, scale);
                    if (score == 0)
                    {
                        // On a downscaled UI only the bottom bevel may survive.
                        top = y - (start.Bottom - 3) * scale;
                        score = Check(bronze, width, height, tab, left, top, scale);
                    }
                    if (score > best)
                    {
                        left = Align(bronze, width, tab, left, top, scale);
                        if (!ConfirmSides(bronze, width, tab, left, top, scale)) continue;
                        result = Fit(tab, left, top, scale, width, height);
                        best = score;
                    }
                }
            }
        }
        return result;
    }

    private static int Rim(byte[] bronze, int p, int step, int radius, int stride)
    {
        int best = 0;
        for (int d = -radius; d <= radius; d++)
        {
            int i = p + d * stride;
            int value = (bronze[i - step] + bronze[i] + bronze[i + step]) / 3;
            best = Math.Max(best, Math.Min(100, value) - Math.Abs(d) * 6);
        }
        return best;
    }

    private static int Check(byte[] bronze, int width, int height, Layout tab, double left, double top, double scale)
    {
        int hits = 0, score = 0, misses = 0;
        int step = (int)Math.Round(14 * scale);
        int radius = 2 + (int)Math.Round(2 * scale);
        foreach (Rectangle slot in tab.Slots)
        {
            int x = (int)Math.Round(left + (slot.X + slot.Width / 2) * scale);
            int y = (int)Math.Round(top + (slot.Top + 2) * scale);
            int bottom = (int)Math.Round(top + (slot.Bottom - 3) * scale);
            if (left + slot.Left * scale < 0 || left + slot.Right * scale > width ||
                top + slot.Top * scale < 0 || top + slot.Bottom * scale > height ||
                y < radius || bottom + radius >= height) return 0;
            int upper = Rim(bronze, y * width + x, step, radius, width);
            int lower = Rim(bronze, bottom * width + x, step, radius, width);
            int inside = (y + (int)Math.Round(8 * scale)) * width + x;
            // At small scales a dim bottom bevel can disappear during
            // resampling. Still require a strong top edge and dark interior.
            bool rim = upper >= 35 && (lower >= 25 || (scale < .55 && upper >= 50));
            if (rim && (bronze[inside - step] == 0 || bronze[inside + step] == 0)) hits++;
            else if (++misses * 4 > tab.Slots.Count) return 0;
            score += upper + lower;
        }
        return (score + 100 * hits) / tab.Slots.Count;
    }

    // A resized gilded frame can leave a long uninterrupted run on just
    // one side of the top edge. Locate the actual vertical bevels before
    // projecting the counter regions. Use all slots, even empty ones.
    private static double Align(byte[] bronze, int width, Layout tab, double left, double top, double scale)
    {
        int radius = (int)Math.Ceiling(12 * scale);
        int step = (int)Math.Round(14 * scale) * width;
        int best = 0, offset = 0;
        for (int d = -radius; d <= radius; d++)
        {
            int score = 0;
            foreach (Rectangle r in tab.Slots)
            {
                int y = (int)Math.Round(top + (r.Top + r.Height / 2) * scale);
                int x1 = d + (int)Math.Floor(left + (r.Left + 2.5) * scale);
                int x2 = d + (int)Math.Floor(left + (r.Right - 2.5) * scale);
                if (x1 < 0 || x2 >= width) continue;
                int a = y * width + x1;
                int b = y * width + x2;
                score += bronze[a - step] + bronze[a] + bronze[a + step] +
                         bronze[b - step] + bronze[b] + bronze[b + step];
            }
            if (score > best)
            {
                best = score;
                offset = d;
            }
        }
        // Mixed gold and bronze borders differ in thickness by a pixel.
        // Prefer the measured row center when that explains the difference.
        return Math.Abs(offset) <= 1 ? left : left + offset;
    }

    // At low resolution a uniform inventory grid can fit even the staggered
    // rows. Reject it if frames continue through a known gap.
    private static bool ConfirmSides(byte[] bronze, int width, Layout tab, double left, double top, double scale)
    {
        int hits = CountSides(bronze, width, tab.Slots, left, top, scale);
        if (hits * 4 < tab.Slots.Count * 3) return false;
        int extra = CountSides(bronze, width, tab.Gaps, left, top, scale);
        return extra >= 0 && extra * 2 <= tab.Gaps.Count;
    }

    // Parchment and scenery can match several isolated bronze samples.
    // A slot has a straight metal edge with a contrasting interior along
    // most of the same column. Allow gaps for artwork and stack counts.
    private static bool FramedSide(byte[] bronze, int center, int step, int radius, int inset)
    {
        for (int d = -radius; d <= radius; d++)
        {
            int hits = 0;
            for (int j = -4; j <= 4; j++)
            {
                int p = center + d + j * step;
                if (bronze[p] != 0 && bronze[p + inset] == 0) hits++;
            }
            if (hits >= 6) return true;
        }
        return false;
    }

    private static int CountSides(byte[] bronze, int width, List<Rectangle> slots, double left, double top, double scale)
    {
        int hits = 0, radius = 2 + (int)Math.Round(2 * scale);
        int step = (int)Math.Round(5 * scale) * width;
        int inset = (int)Math.Round(7 * scale);
        foreach (Rectangle r in slots)
        {
            int y = (int)Math.Round(top + (r.Top + r.Height / 2) * scale);
            int a = (int)Math.Floor(left + (r.Left + 2.5) * scale);
            int b = (int)Math.Floor(left + (r.Right - 2.5) * scale);
            if (a < radius || b + radius >= width || left + r.Left * scale < 0 || left + r.Right * scale > width)
                return -1;
            if (FramedSide(bronze, y * width + a, step, radius, inset) &&
                FramedSide(bronze, y * width + b, step, radius, -inset)) hits++;
        }
        return hits;
    }

    private static StashGrid Fit(Layout tab, double left, double top, double scale, int width, int height)
    {
        var cells = new Rectangle[tab.Slots.Count];
        for (int i = 0; i < cells.Length; i++)
        {
            Rectangle r = tab.Slots[i];
            cells[i] = Rectangle.FromLTRB((int)Math.Round(left + r.Left * scale), (int)Math.Round(top + r.Top * scale),
                (int)Math.Round(left + r.Right * scale), (int)Math.Round(top + r.Bottom * scale));
        }
        int side = (int)Math.Round(801 * scale);
        var panel = new Rectangle((int)Math.Round(left + tab.Panel.X * scale),
            (int)Math.Round(top + tab.Panel.Y * scale), side, side);
        return new StashGrid { Kind = tab.Kind, Cells = cells,
            Bounds = Rectangle.Intersect(new Rectangle(0, 0, width, height), panel) };
    }
}
