using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal static class EclipseReader
{
    // Measure the artwork inside the skill frame, independent of the key label.
    private const int Side = 44, Stride = Side + 1;

    // 1 = ready, 0 = dim, obscured or a different skill, -1 = invalid crop.
    internal static int Read(Bitmap icon)
    {
        if (icon == null || icon.Width != icon.Height || icon.Width < 16) return -1;
        var sums = new int[Stride * Stride];
        var pixels = icon.LockBits(new Rectangle(Point.Empty, icon.Size), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            if (ShroudReader.HasCooldownLine(pixels, icon.Width)) return 0;
            // Sum green levels on a fixed grid so each region can be checked
            // across small HUD shifts without recapturing or resizing a bitmap.
            int teal = 0;
            for (int y = 0; y < Side; y++)
            {
                int row = (2 * y + 1) * pixels.Height / (2 * Side) * pixels.Stride;
                int total = 0;
                for (int x = 0; x < Side; x++)
                {
                    int p = row + (2 * x + 1) * pixels.Width / (2 * Side) * 3;
                    int b = Marshal.ReadByte(pixels.Scan0, p);
                    int g = Marshal.ReadByte(pixels.Scan0, p + 1);
                    int r = Marshal.ReadByte(pixels.Scan0, p + 2);
                    if (g - r >= 16 && b - r >= 8 && b <= g + 8) teal++;
                    total += g;
                    int i = y * Stride + x + 1;
                    sums[i + Stride] = sums[i] + total;
                }
            }
            if (teal < Side * Side * 2 / 5) return 0;
        }
        finally { icon.UnlockBits(pixels); }

        for (int y = -2; y <= 2; y++)
        for (int x = -8; x <= 8; x++)
        {
            // Both diagonal highlights fade when the skill is unavailable.
            if (Mean(sums, x + 8, y + 2, 8, 6) < 140 ||
                Mean(sums, x + 28, y + 29, 8, 9) < 145) continue;
            // Check the last shaded sector just left of the dark disc, then
            // the narrow silhouette with a brighter patch on either side.
            if (Mean(sums, x + 17, y + 6, 4, 10) < 50) continue;
            if (Mean(sums, x + 19, y + 4, 13, 7) > 70 ||
                Mean(sums, x + 20, y + 16, 4, 16) > 82) continue;
            int left = Mean(sums, x + 15, y + 18, 5, 15);
            int right = Mean(sums, x + 25, y + 18, 7, 12);
            if (left >= 85 && right >= 85 && left + right >= 205 &&
                Math.Abs(Mean(sums, x + 8, y + 13, 7, 15) - 77) < 40 &&
                Math.Abs(Mean(sums, x + 8, y + 33, 7, 7) - 87) < 45) return 1;
        }
        return 0;
    }

    private static int Mean(int[] sums, int x, int y, int w, int h)
    {
        int top = y * Stride + x, bottom = top + h * Stride;
        return (sums[bottom + w] - sums[bottom] - sums[top + w] + sums[top]) / (w * h);
    }
}
