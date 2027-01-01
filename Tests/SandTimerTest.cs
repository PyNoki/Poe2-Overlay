using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal static class SandTimerTest
{
    // A rough gold crescent drawn from solid shapes, without game artwork.
    internal static void DrawSand(Graphics g, int x)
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

    internal static void Plate(Graphics g, int x, int m, int t, int u)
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
        var timer = new SandCountdown();
        if (timer.Observe(3, 0) != 3 || timer.Observe(3, 800) != 3 || timer.Observe(0, 1050) != 2 ||
            timer.Observe(-1, 1600) != 2 || timer.Observe(1, 2050) != 1 || timer.Observe(-1, 3050) != 0)
            throw new InvalidOperationException("Sand blinked or outlived its countdown after missed frames.");
        if (timer.Observe(5, 3200) != 5 || timer.Observe(16, 3360) != 5 ||
            timer.Observe(0, 3520) != 5 || timer.Observe(15, 3680) != 15)
            throw new InvalidOperationException("Sand refresh across a missed frame or second boundary.");
        timer.Clear();
        if (timer.Observe(0, 3840) != 0)
            throw new InvalidOperationException("Sand survived an explicit reset.");
        if (timer.Observe(13, 4000) != 13 || timer.Observe(-1, 7120) != 10 ||
            timer.Observe(0, 8400) != 9 || timer.Observe(-1, 8560) != 9 ||
            timer.Observe(-1, 16720) != 1 || timer.Observe(-1, 17000) != 0)
            throw new InvalidOperationException("An obscured plate must count down to the original deadline.");
        if (timer.Observe(8, 18000) != 8 || timer.Observe(SandTimer.Expired, 18160) != 8 ||
            timer.Observe(8, 18320) != 8 || timer.Observe(SandTimer.Expired, 18960) != 8 ||
            timer.Observe(SandTimer.Expired, 19120) != 0)
            throw new InvalidOperationException("Sand did not distinguish isolated and confirmed early zeros.");
        // Check a lowered first row, then wrapped slots across the second row.
        foreach (int offset in new[] { 12, 70, 96, 112, 132 })
        using (var lower = BuffStrip(1360))
        {
            using (var g = Graphics.FromImage(lower))
            {
                g.Clear(Color.Black);
                if (offset > 12)
                {
                    g.FillEllipse(Brushes.DarkRed, 420, 22, 44, 44);
                    Plate(g, 442, 0, 1, 0);
                }
                g.TranslateTransform(0, offset);
                Plate(g, 350, 0, 0, 5);
            }
            Expect(lower, 0);
            using (var g = Graphics.FromImage(lower))
            {
                g.TranslateTransform(0, offset);
                DrawSand(g, 442);
                Plate(g, 442, 0, 1, 6);
            }
            Expect(lower, 16);
            Expect(lower, 0, false);
            using (var clipped = lower.Clone(new Rectangle(0, 0, lower.Width, offset + 94), lower.PixelFormat))
                Expect(clipped, -1);
        }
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
            timer.Clear();
            timer.Observe(1, 0);
            if (timer.Observe(InfusionReader.Read(strip, 1360).SandSample, 160) != 0)
                throw new InvalidOperationException("Visible 0:00 did not end Sand immediately.");
            using (var g = Graphics.FromImage(strip)) g.FillRectangle(Brushes.Black, x - 7, 86, 6, 12);
            Expect(strip, -1); // Missing colon.
        }
    }

    private static Bitmap BuffStrip(int height)
    {
        var size = InfusionReader.StripSize(new Size(height * 16 / 9, height));
        return new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb);
    }

    // Two screen shares of the same HUD. Trim the outside border and retain
    // the full buff row so a brighter timer nearby can compete with Sand.
    internal static void ReplayRows(string fivePath, string thirteenPath)
    {
        using (var five = new Bitmap(fivePath))
        using (var thirteen = new Bitmap(thirteenPath))
        foreach (int height in new[] { 720, 768, 800, 847, 850, 856, 900, 960, 1024, 1080, 1152, 1200,
            1280, 1353, 1360, 1440, 1600, 1800, 2160 })
        foreach (var mode in new[] { InterpolationMode.NearestNeighbor, InterpolationMode.HighQualityBilinear,
            InterpolationMode.HighQualityBicubic })
        using (var frame = BuffStrip(height))
        {
            var timer = new SandCountdown();
            for (int i = 0; i < 5; i++)
            {
                var source = i == 0 || i == 4 ? five : thirteen;
                int top = source == five ? 11 : 14;
                int width = (int)Math.Round(source.Width * height / 847.0);
                using (var g = Graphics.FromImage(frame))
                {
                    g.Clear(Color.Black);
                    g.InterpolationMode = mode;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    // Simulate a wrap to row two and back with the original pixels.
                    int y = i == 3 ? (int)Math.Round(102 * height / 1360.0) : 0;
                    g.DrawImage(source, new Rectangle(0, y, width, height),
                        new Rectangle(0, top, source.Width, 847), GraphicsUnit.Pixel);
                }
                var buffs = InfusionReader.Read(frame, height);
                if (buffs.Frenzy != (source == five ? 4 : 0))
                    throw new InvalidOperationException("Wrong Frenzy count at " + height + "p " + mode);
                int read = buffs.SandSample;
                int shown = timer.Observe(read, i == 4 ? 8320 : i * 160);
                if (read != (source == five ? 5 : 13) || shown != (i < 2 || i == 4 ? 5 : 13))
                    throw new InvalidOperationException("Sand row shift at " + height + "p " + mode +
                        " frame " + i + ", read " + read + ", showed " + shown);
            }
        }
    }

    // Replay the original 0:16 and 0:05 crops while moving across the buff row,
    // refreshing, covering the timer plate, then removing the icon altogether.
    internal static void Replay(string sixteenPath, string fivePath)
    {
        int[] samples = { 5, 0, 5, 16, 0, 16, -1, -1, -1, -1, -1, -1, -1,  0,  0,  0,  0,  0,  0,  0,  0,  0,  0, 0 };
        int[] display = { 5, 5, 5,  5, 5, 16, 16, 16, 16, 16, 16, 16, 15, 15, 15, 15, 15, 15, 14, 14, 14, 14, 14, 0 };
        using (var sixteen = new Bitmap(sixteenPath))
        using (var five = new Bitmap(fivePath))
        foreach (int height in new[] { 720, 768, 800, 850, 856, 900, 960, 1024, 1080, 1152, 1200,
            1280, 1353, 1360, 1440, 1600, 1800, 2160 })
        foreach (var mode in new[] { InterpolationMode.NearestNeighbor, InterpolationMode.HighQualityBilinear,
            InterpolationMode.HighQualityBicubic })
        using (var frame = BuffStrip(height))
        {
            var timer = new SandCountdown();
            double scale = height / 856.0;
            int width = (int)Math.Round(55 * scale);
            for (int i = 0; i < samples.Length; i++)
            {
                int sample = samples[i];
                using (var g = Graphics.FromImage(frame))
                {
                    g.Clear(Color.Black);
                    if (sample != 0)
                    {
                        g.InterpolationMode = mode;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        var source = new Rectangle(sample == 5 ? 37 : 219, sample == 5 ? 14 : 27, 55, 68);
                        var target = new Rectangle(i % 3 * (frame.Width - width) / 2, i % 3 - 1,
                            width, (int)Math.Round(68 * scale));
                        g.DrawImage(sample == 5 ? five : sixteen, target, source, GraphicsUnit.Pixel);
                        if (sample < 0) g.FillRectangle(Brushes.Black, 0, (int)(48 * scale), frame.Width, frame.Height);
                    }
                }
                int actual = InfusionReader.Read(frame, height).SandSample;
                int shown = timer.Observe(actual, i * 160);
                if (actual != sample || shown != display[i])
                    throw new InvalidOperationException("Sand replay failed at " + height + "p " + mode +
                        " frame " + i + ", read " + actual + ", showed " + shown);
            }
        }
    }
}
