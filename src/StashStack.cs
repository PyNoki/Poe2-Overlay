using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal static class StashStack
{
    // Stash cells include the metal frame. The counter inside uses the
    // same typeface and position as an inventory stack. A dim placeholder
    // also has artwork, so distinguish it from an unreadable occupied slot.
    public static int Read(Bitmap capture, Rectangle cell, bool otherTab = false, int slotSize = 0, bool cornerBadge = false)
    {
        if (capture == null || cell.Width < 24 || cell.Height < 24 ||
            !new Rectangle(0, 0, capture.Width, capture.Height).Contains(cell))
            return -1;

        // Large fragment frames use the same upper-left counter as the
        // ordinary slots. Check occupancy over the full piece of artwork.
        int side = Math.Min(cell.Width, cell.Height);
        if (slotSize > 0) side = Math.Min(side, slotSize);
        int border = (int)Math.Round(side * 5.0 / 76);
        Rectangle center = Rectangle.Inflate(cell, -2 * border, -2 * border);
        if (IsPlaceholder(capture, center, otherTab, cornerBadge ? 3 * border : 0))
            return 0;

        if (slotSize > 0 && Math.Max(cell.Width, cell.Height) > 1.5 * slotSize)
            cell.Size = new Size(side, side);
        Rectangle icon = Rectangle.Inflate(cell, -border, -border);
        int count = RitualStack.Read(capture, icon);
        if (otherTab)
        {
            count = ReadCounter(capture, cell, icon, count);
            if (icon.Width < 60 || count <= 0)
                count = CheckScaledCounter(capture, cell, icon, count);
        }
        // Retry small counters at the normal sampling size. Below 45 px the
        // interpolation can merge adjacent digits and truncate large stacks.
        if (count == 0 && icon.Width >= 45 && icon.Width < 66)
        {
            // Include the inner bevel in case rounding put the fitted
            // top or left edge one pixel inside the counter's margin.
            icon.Offset(-1, -1);
            count = Sample(capture,icon,66);
        }
        return count > 0 ? count : -1;
    }

    // Check the digits at a consistent scale. A cropped leading "1" or
    // merged neighbouring digits must not turn a large stack into a single.
    private static int ReadCounter(Bitmap frame, Rectangle cell, Rectangle icon, int direct)
    {
        if (icon.Width < 45 && direct <= 0) return -1;
        int edge = Math.Max(2,(int)Math.Round(cell.Width * 4.25 / 76));
        var area = Rectangle.Inflate(cell, -edge, -edge);
        int first = Sample(frame,area,60);
        int second = Sample(frame,area,64);
        if (first > 0 && second > 0 && first != second) return -1;
        int count = Math.Max(first,second);
        if (count > 0 && direct > 0 && count != direct)
        {
            if (icon.Width < 45 || count < direct) return -1;
            // A clipped margin can lose the first digit. Require the
            // other reads to agree before accepting a longer number.
            if (first != second && Sample(frame,area,66) != count) return -1;
        }
        if (count <= 0) count = direct;
        if (count <= 0 && icon.Width >= 45)
        {
            edge = Math.Max(2,(int)Math.Round(cell.Width * 4.0 / 68));
            count = Sample(frame,Rectangle.Inflate(cell,-edge,-edge),64);
        }
        // A small offset can crop the leading stroke at every sample size.
        // Check a wider margin before trusting a short counter.
        if (count < 100)
        {
            int margin = Math.Max(2,(int)Math.Round(cell.Width * 3.0 / 76));
            int wide = Sample(frame,Rectangle.Inflate(cell,-margin,-margin),60);
            if (wide >= (count < 10 ? 10 : 100)) return -1;
        }
        return count;
    }

    // At small UI sizes a bright icon can tint an entire trailing digit.
    // Check both margins with a little more colour tolerance. Reject a
    // partial read unless independent samples agree on the full number.
    private static int CheckScaledCounter(Bitmap frame, Rectangle cell, Rectangle icon, int count)
    {
        if (icon.Width < 45 && count <= 0) return -1;
        int edge = Math.Max(2, (int)Math.Round(cell.Width * 3.0 / 76));
        var wide = Rectangle.Inflate(cell, -edge, -edge);
        int best = count, votes = 0;
        foreach (var area in new[] { icon, wide })
        foreach (int size in new[] { 60, 64, 66 })
        {
            int sample = Sample(frame, area, size, true);
            if (sample <= 0) continue;
            // Only a clipped first or last digit explains a shorter read.
            // Conflicting glyphs of the same length need manual checking.
            if (best > 0 && sample != best)
            {
                string longer = Math.Max(best, sample).ToString();
                string shorter = Math.Min(best, sample).ToString();
                if (!longer.StartsWith(shorter) && !longer.EndsWith(shorter)) return -1;
            }
            if (sample > best) { best = sample; votes = 1; }
            else if (sample == best) votes++;
        }
        if (icon.Width < 45 && (count != best || votes < 2)) return -1;
        return best == count || votes >= 2 ? best : -1;
    }

    private static int Sample(Bitmap frame, Rectangle area, int size, bool scaledStorage = false)
    {
        using (var normal = new Bitmap(size,size,PixelFormat.Format24bppRgb))
        {
            var rect = new Rectangle(0,0,size,size);
            using (var g = Graphics.FromImage(normal))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(frame,rect,area,GraphicsUnit.Pixel);
            }
            return RitualStack.Read(normal,rect,scaledStorage);
        }
    }

    private static bool IsPlaceholder(Bitmap capture, Rectangle center, bool otherTab, int badge)
    {
        // Ignore isolated bright specks. Dim rune and soul core outlines
        // never have a patch of full-brightness color in the slot interior.
        int bright = 0, tint = 0, limit = Math.Max(2, center.Width * center.Height / 250);
        int lightest=0, darkest=255;
        var bits = capture.LockBits(center, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var row = new byte[center.Width * 3];
            for (int y = 0; y < center.Height; ++y)
            {
                Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), row, 0, row.Length);
                // The Omens tab pins a currency emblem over the top left
                // of each group, even if all the storage slots are empty.
                for (int p = 3 * Math.Max(0, badge - y); p < row.Length; p += 3)
                {
                    if (row[p] >= row[p+1] + 6 && row[p] >= row[p+2] + 6) tint++;
                    int light = Math.Max(row[p],Math.Max(row[p+1],row[p+2]));
                    if (light > lightest) lightest = light;
                    if (light < darkest) darkest = light;
                    if ((row[p] > 90 || row[p+1] > 90 || row[p+2] > 90) && ++bright >= limit)
                        return false;
                }
            }
            // An opaque tooltip can be just as dark as an empty cell. Without
            // a trace of the blue or violet placeholder, leave it unverified.
            return otherTab ? lightest-darkest >= 6 : tint >= 2 * limit;
        }
        finally { capture.UnlockBits(bits); }
    }
}
