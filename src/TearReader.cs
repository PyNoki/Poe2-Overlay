using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Read the small charge counter, independent of how much of the icon is shaded.
internal static class TearReader
{
    private const int Width = 56, Height = 48;

    // The first strokes sit just outside the square used for skill readiness.
    internal static Rectangle Area(Rectangle slot)
    {
        int width = (int)Math.Round(slot.Width * Width / 44.0);
        int height = (int)Math.Round(slot.Height * Height / 44.0);
        return new Rectangle(slot.Right - width, slot.Bottom - height, width, height);
    }

    // White ink density in a 6 by 7 grid. Match the full zero as well as the
    // positive counts so the right edge of a zero cannot stand in for a one.
    private const string Zero = "048882" + "281178" + "660038" + "660028" + "670028" + "482056" + "168671";
    private const string One = "278200" + "148300" + "028300" + "028300" + "028300" + "028300" + "028300";
    private const string Two = "286850" + "140581" + "000580" + "001740" + "005500" + "046210" + "288883";

    internal static int Read(Bitmap icon)
    {
        if (icon == null || icon.Width < 19 || icon.Height < 16 ||
            Math.Abs(icon.Width * Height - icon.Height * Width) > Width) return -1;
        var pixels = icon.LockBits(new Rectangle(Point.Empty, icon.Size), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            // A white number alone can belong to an entirely different skill.
            int purple = 0;
            for (int y = 17; y < 41; y += 2)
            for (int x = 20; x < 48; x += 2)
            {
                int p = Offset(pixels, x, y);
                int b = Marshal.ReadByte(pixels.Scan0, p);
                int g = Marshal.ReadByte(pixels.Scan0, p + 1);
                int r = Marshal.ReadByte(pixels.Scan0, p + 2);
                if (b - g > 26 && r - g > 12 && b > r - 15) purple++;
            }
            if (purple < 85) return 0;

            // Normalize only the counter corner. Reject the violet highlights
            // and the dark areas behind the digits before matching the strokes.
            var ink = new byte[22, 30];
            for (int y = 0; y < 22; y++)
            for (int x = 0; x < 30; x++)
            {
                int p = Offset(pixels, x, y);
                int b = Marshal.ReadByte(pixels.Scan0, p);
                int g = Marshal.ReadByte(pixels.Scan0, p + 1);
                int r = Marshal.ReadByte(pixels.Scan0, p + 2);
                int low = Math.Min(r, Math.Min(g, b)), high = Math.Max(r, Math.Max(g, b));
                ink[y, x] = (byte)Math.Max(0, low - (high - low) / 2 - 25);
            }
            return Match(ink, icon.Width);
        }
        finally { icon.UnlockBits(pixels); }
    }

    private static int Offset(BitmapData p, int x, int y)
    {
        return (2 * y + 1) * p.Height / (2 * Height) * p.Stride +
            (2 * x + 1) * p.Width / (2 * Width) * 3;
    }

    private static int Match(byte[,] ink, int width)
    {
        // Search a few pixels around the expected HUD anchor. Use the best
        // correlation for each shape so small text scaling changes are harmless.
        double zero = 0, one = 0, two = 0;
        for (int y = 2; y <= 8; y++)
        for (int x = 0; x <= 18; x++)
        {
            int energy = 0, z = 0, a = 0, b = 0;
            for (int i = 0; i < One.Length; i++)
            {
                int u = x + i % 6 * 2, v = y + i / 6 * 2;
                int light = (ink[v, u] + ink[v + 1, u] + ink[v, u + 1] + ink[v + 1, u + 1]) / 4;
                energy += light * light;
                z += light * (Zero[i] - '0');
                a += light * (One[i] - '0');
                b += light * (Two[i] - '0');
            }
            if (energy < 95000) continue;
            zero = Math.Max(zero, z / Math.Sqrt(energy * EnergyZero));
            one = Math.Max(one, a / Math.Sqrt(energy * EnergyOne));
            two = Math.Max(two, b / Math.Sqrt(energy * EnergyTwo));
        }
        double cutoff = width < 32 ? .75 : .84;
        if (zero + .035 >= Math.Max(one, two)) return 0;
        if (one >= cutoff && one > two + .035) return 1;
        // At very small scales the downstroke of a 2 can resemble a 1.
        if (two >= cutoff && two > one + .035) return 2;
        if (width < 24 && two > .86 && two > one) return 2;
        return 0;
    }

    private static readonly double EnergyZero = Energy(Zero), EnergyOne = Energy(One), EnergyTwo = Energy(Two);

    private static double Energy(string pattern)
    {
        int sum = 0;
        foreach (char c in pattern) sum += (c - '0') * (c - '0');
        return sum;
    }
}
