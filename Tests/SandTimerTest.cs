using System;
using System.Drawing;
using System.Drawing.Imaging;

internal static class SandTimerTest
{
    // A rough gold crescent drawn from solid shapes, without game artwork.
    private static void DrawSand(Graphics g, int x)
    {
        using (var brown = new SolidBrush(Color.FromArgb(36, 23, 13)))
        using (var shade = new SolidBrush(Color.FromArgb(115, 86, 50)))
        using (var gold = new SolidBrush(Color.FromArgb(180, 149, 104)))
        using (var light = new SolidBrush(Color.FromArgb(232, 226, 196)))
        {
            g.FillRectangle(brown, x - 24, 20, 48, 48);
            g.FillEllipse(shade, x - 20, 23, 43, 41);
            g.FillEllipse(gold, x - 13, 22, 24, 5);
            g.FillEllipse(gold, x - 8, 33, 29, 25);
            g.FillEllipse(light, x + 5, 30, 16, 19);
            g.FillEllipse(brown, x - 24, 28, 22, 28);
        }
    }

    // Independent, hand-drawn glyphs on the dark plate below the buff.
    private static void Digit(Graphics g, int x, int n)
    {
        using (var pen = new Pen(Color.White, 2))
        {
            if (n == 0)
                g.DrawEllipse(pen, x + 1, 87, 6, 10);
            else if (n == 1)
            {
                g.DrawLine(pen, x + 2, 89, x + 5, 87);
                g.DrawLine(pen, x + 5, 86, x + 5, 98);
            }
            else if (n == 5)
                g.DrawLines(pen, new[] { new Point(x + 8, 87), new Point(x + 1, 87),
                    new Point(x + 1, 91), new Point(x + 5, 91), new Point(x + 7, 93),
                    new Point(x + 7, 95), new Point(x + 5, 97), new Point(x, 97) });
            else if (n == 6)
            {
                g.DrawEllipse(pen, x + 1, 91, 6, 6);
                g.DrawLines(pen, new[] { new Point(x + 1, 94), new Point(x + 1, 90),
                    new Point(x + 4, 87), new Point(x + 8, 87) });
            }
            else throw new ArgumentException("Unexpected test digit.");
        }
    }

    private static void Plate(Graphics g, int x, int m, int t, int u)
    {
        g.FillRectangle(Brushes.Black, x - 23, 80, 46, 24);
        Digit(g, x - 16, m);
        g.FillRectangle(Brushes.White, x - 6, 90, 3, 2);
        g.FillRectangle(Brushes.White, x - 6, 95, 3, 2);
        Digit(g, x - 1, t);
        Digit(g, x + 8, u);
    }

    private static void Expect(Bitmap strip, int seconds, bool enabled = true)
    {
        int actual = InfusionReader.Read(strip, 1360, true, enabled).SandSeconds;
        if (actual != seconds)
            throw new InvalidOperationException("Expected Sand " + seconds + ", read " + actual + ".");
    }

    internal static void Run()
    {
        using (var strip = new Bitmap(800, 108, PixelFormat.Format24bppRgb))
        foreach (int x in new[] { 55, 420, 745 })
        {
            using (var g = Graphics.FromImage(strip))
            {
                g.Clear(Color.Black);
                int other = x == 55 ? x + 90 : x - 90;
                g.FillEllipse(Brushes.DarkRed, other - 22, 22, 44, 44);
                Plate(g, other, 0, 1, 0);
            }
            Expect(strip, 0);
            using (var g = Graphics.FromImage(strip)) DrawSand(g, x);
            Expect(strip, -1); // The neighbouring buff still has a visible timer.
            using (var g = Graphics.FromImage(strip)) Plate(g, x, 0, 1, 6);
            Expect(strip, 16);
            Expect(strip, 0, false);
            using (var clipped = strip.Clone(new Rectangle(0, 0, strip.Width, 94), strip.PixelFormat))
                Expect(clipped, -1);
            using (var g = Graphics.FromImage(strip)) Plate(g, x, 0, 0, 5);
            Expect(strip, 5);
            using (var g = Graphics.FromImage(strip)) Plate(g, x, 1, 0, 5);
            Expect(strip, 65);
            using (var g = Graphics.FromImage(strip)) Plate(g, x, 0, 6, 0);
            Expect(strip, -1); // Invalid seconds.
            using (var g = Graphics.FromImage(strip)) Plate(g, x, 0, 0, 0);
            Expect(strip, 0);
            using (var g = Graphics.FromImage(strip)) g.FillRectangle(Brushes.Black, x - 7, 86, 6, 12);
            Expect(strip, -1); // Missing colon.
        }
    }
}
