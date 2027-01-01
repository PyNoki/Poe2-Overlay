using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal static class ShroudReader
{
    // Approximate light levels in the inner 36px of the lit skill at 1360p.
    // The silver highlights flank a dark figure with an off-centre shoulder.
    private static readonly int[] Ready =
    {
        190, 170, 110,  85,  90, 120,
        160, 120, 110,  85, 135, 170,
        150,  80,  75,  75, 105, 155,
        140,  80,  25,  45,  30, 145,
        115, 105,  50,  25,  30, 155,
        125, 125,  40,  10, 150, 135
    };

    // 1 = fully lit, 0 = no ready match, -1 = invalid sample.
    internal static int Read(Bitmap icon)
    {
        if (icon == null || icon.Width != icon.Height || icon.Width < 16) return -1;
        int size = icon.Width, stride = size + 1;
        var sums = new int[stride * stride];
        var pixels = icon.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            if (HasCooldownLine(pixels, size)) return 0;
            // One pass over this slot. Summed rows let us test small shifts
            // in the HUD anchor without scaling the bitmap or sampling it again.
            int colour = 0;
            for (int y = 0; y < size; y++)
            {
                int total = 0;
                for (int x = 0; x < size; x++)
                {
                    int p = y * pixels.Stride + x * 3;
                    int b = Marshal.ReadByte(pixels.Scan0, p);
                    int g = Marshal.ReadByte(pixels.Scan0, p + 1);
                    int r = Marshal.ReadByte(pixels.Scan0, p + 2);
                    colour += Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
                    total += (r + g + b) / 3;
                    int i = y * stride + x + 1;
                    sums[i + stride] = sums[i] + total;
                }
            }
            if (colour > size * size * 32) return 0;
        }
        finally { icon.UnlockBits(pixels); }

        double scale = size / 44.0;
        int[] edges = new int[7];
        for (int i = 0; i < edges.Length; i++)
            edges[i] = (int)Math.Round((4 + 6 * i) * scale);
        int dx = (int)Math.Ceiling(8 * scale), dy = (int)Math.Ceiling(3 * scale);
        int best = 22 * Ready.Length;
        int lastSector = 0;
        for (int y = -dy; y <= dy; y++)
        for (int x = -dx; x <= dx; x++)
        {
            int error = 0, topLeft = 0;
            for (int i = 0; i < Ready.Length && error < best; i++)
            {
                int left = Math.Max(0, edges[i % 6] + x);
                int right = Math.Min(size, edges[i % 6 + 1] + x);
                int top = edges[i / 6] + y, bottom = edges[i / 6 + 1] + y;
                if (right <= left || top < 0 || bottom > size) { error = best; break; }
                int sum = sums[bottom * stride + right] - sums[bottom * stride + left]
                    - sums[top * stride + right] + sums[top * stride + left];
                int light = sum / ((right - left) * (bottom - top));
                error += Math.Abs(light - Ready[i]);
                if (i == 2 || i == 8) topLeft += light;
            }
            if (error >= best) continue;
            best = error;
            lastSector = topLeft;
        }
        // The cooldown clears clockwise. Check the final slice left of
        // twelve o'clock as well, even when the rest already looks ready.
        return lastSector >= (size < 22 ? 150 : 165) ? 1 : 0;
    }

    // A thin grey radial line remains at twelve o'clock until the timer
    // clears, even when the shaded wedge is down to its last few pixels.
    internal static bool HasCooldownLine(BitmapData pixels, int size)
    {
        int start = size / 12, end = size * 2 / 5;
        for (int x = size / 4; x < size * 3 / 4; x++)
        {
            int grey = 0;
            for (int y = start; y < end; y++)
            {
                int p = y * pixels.Stride + x * 3;
                int g = Marshal.ReadByte(pixels.Scan0, p + 1);
                if (Math.Abs(g - 102) <= 7 && Math.Abs(Marshal.ReadByte(pixels.Scan0, p) - g) <= 3 &&
                    Math.Abs(Marshal.ReadByte(pixels.Scan0, p + 2) - g) <= 3)
                    grey++;
            }
            if (grey * 5 >= (end - start) * 4) return true;
        }
        return false;
    }
}
