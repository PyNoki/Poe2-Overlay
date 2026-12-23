using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// The narrow Rage gauge above the mouse bindings is anchored to the bottom
// right of the keyboard/mouse HUD. Distances below are for a 1360px client.
internal static class RageReader
{
    internal static Rectangle Area(Size client)
    {
        double scale = client.Height / 1360.0;
        int left = client.Width - (int)Math.Ceiling(602 * scale);
        if (client.Height < 480 || left < 0)
            return Rectangle.Empty;
        return Rectangle.FromLTRB(left, client.Height - (int)Math.Ceiling(193 * scale),
            client.Width - (int)Math.Floor(284 * scale), client.Height - (int)Math.Floor(173 * scale));
    }

    // The bar gives a fraction, not an exact numeric reading. Only report
    // zero for an empty gauge with a recognizable frame, otherwise return -1.
    internal static int Read(Bitmap area, Size client, int maximum)
    {
        Rectangle bounds = Area(client);
        if (maximum < 1 || area == null || bounds.IsEmpty || area.Size != bounds.Size)
            return -1;
        double scale = client.Height / 1360.0;
        int width = (int)Math.Round(290 * scale);
        int center = client.Width - bounds.Left - (int)Math.Round(443 * scale);
        int bottom = client.Height - bounds.Top;
        int startY = bottom - (int)Math.Ceiling(186 * scale);
        int endY = bottom - (int)Math.Floor(179 * scale);
        var pixels = area.LockBits(new Rectangle(Point.Empty, area.Size), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            // Both a pale upper rail and a dark divider run across the gauge.
            // This rejects red spell effects and missing or covered HUDs.
            int rim = bottom - (int)Math.Round(189 * scale);
            int divider = bottom - (int)Math.Round(177 * scale);
            int inset = width * 9 / 20;
            int tolerance = (int)Math.Ceiling(2 * scale);
            if (!HasFrame(pixels, center - inset, center + inset, rim, divider, tolerance))
                return -1;

            // Allow a small horizontal shift with different aspect ratios.
            // Count red columns in either fill direction, excluding isolated
            // noise and rejecting partial bars disconnected from both ends.
            int first = pixels.Width, last = -1, filled = 0;
            int need = Math.Max(1, (int)Math.Round(2.5 * scale));
            for (int x = 0; x < pixels.Width; x++)
            {
                int red = 0;
                for (int y = startY; y <= endY; y++)
                {
                    int p = y * pixels.Stride + 3 * x;
                    int r = Marshal.ReadByte(pixels.Scan0, p + 2);
                    if (r < 66 || r - Marshal.ReadByte(pixels.Scan0, p + 1) < 34 ||
                        r - Marshal.ReadByte(pixels.Scan0, p) < 34)
                        continue;
                    if (++red >= need)
                        break;
                }
                if (red < need) continue;
                first = Math.Min(first, x);
                last = x;
                filled++;
            }
            if (filled == 0) return 0;
            int span = last - first + 1;
            int allowance = (int)Math.Ceiling(12 * scale);
            if (span - filled > tolerance || span > width + allowance ||
                (first > center - width / 2 + allowance && last < center + width / 2 - allowance))
                return -1;
            return Math.Max(1, (int)Math.Round(Math.Min(span, width) * (double)maximum / width));
        }
        finally { area.UnlockBits(pixels); }
    }

    private static bool HasFrame(BitmapData pixels, int left, int right, int rim, int divider, int tolerance)
    {
        for (int y = rim - tolerance; y <= rim + tolerance; y++)
        {
            int matches = 0;
            for (int x = left; x < right; x += 3)
            {
                int top = y * pixels.Stride + x * 3;
                int green = Marshal.ReadByte(pixels.Scan0, top + 1);
                int bottom = Marshal.ReadByte(pixels.Scan0, divider * pixels.Stride + x * 3 + 1);
                if (green >= 65 && bottom < 75 && green - bottom >= 27 &&
                    Math.Abs(Marshal.ReadByte(pixels.Scan0, top + 2) - green) < 45 &&
                    Math.Abs(Marshal.ReadByte(pixels.Scan0, top) - green) < 45)
                    matches++;
            }
            if (matches * 3 >= (right - left) * 0.75)
                return true;
        }
        return false;
    }
}
