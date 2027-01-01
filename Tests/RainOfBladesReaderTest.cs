using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal static class RainOfBladesReaderTest
{
    // A rough diagonal highlight on a dark blue square, without game artwork.
    private static void DrawStreak(Graphics g, int x)
    {
        using (var dark = new SolidBrush(Color.FromArgb(11, 17, 24)))
        using (var blue = new SolidBrush(Color.FromArgb(49, 89, 144)))
        using (var streak = new Pen(Color.FromArgb(164, 216, 238), 7))
        using (var glint = new Pen(Color.FromArgb(99, 156, 181), 6))
        {
            g.FillRectangle(dark, x - 24, 20, 48, 48);
            g.FillRectangle(blue, x - 22, 22, 29, 25);
            g.DrawLine(glint, x - 1, 44, x + 16, 62);
            g.DrawLine(glint, x - 20, 45, x - 16, 54);
            g.DrawLine(streak, x - 16, 23, x + 2, 47);
        }
    }

    private static void Expect(Bitmap strip, int height, InfusionSettings settings, int expected)
    {
        var found = InfusionReader.Read(strip, height, settings);
        if (found.RainOfBladesSample != expected || found.RainOfBladesSeconds != Math.Max(expected, 0) ||
            found.RainOfBladesActive != (expected > 0 || expected == -1) || found.SandSample != 0)
            throw new InvalidOperationException("Rain of Blades at " + height + "p expected " + expected +
                ", read " + found.RainOfBladesSample + ", Sand " + found.SandSample + ".");
    }

    internal static void Run()
    {
        var settings = new InfusionSettings { Enabled = true, TrackRainOfBlades = true };
        foreach (int offset in new[] { 0, 110, 135 })
        using (var strip = new Bitmap(400, 240, PixelFormat.Format24bppRgb))
        {
            int x = offset == 0 ? 55 : 344;
            using (var g = Graphics.FromImage(strip))
            {
                g.Clear(Color.Black);
                g.TranslateTransform(0, offset);
                g.FillRectangle(Brushes.DeepSkyBlue, x - 24, 20, 48, 48);
                SandTimerTest.Plate(g, x == 55 ? x + 90 : x - 90, 0, 1, 0);
            }
            Expect(strip, 1360, settings, 0);
            using (var g = Graphics.FromImage(strip))
            {
                g.TranslateTransform(0, offset);
                DrawStreak(g, x);
            }
            Expect(strip, 1360, settings, -1);
            foreach (int seconds in new[] { 15, 0 })
            {
                using (var g = Graphics.FromImage(strip))
                {
                    g.TranslateTransform(0, offset);
                    SandTimerTest.Plate(g, x, 0, seconds / 10, seconds % 10);
                }
                Expect(strip, 1360, settings, seconds == 0 ? SandTimer.Expired : seconds);
                settings.TrackRainOfBlades = false;
                Expect(strip, 1360, settings, 0);
                settings.TrackRainOfBlades = true;
            }
        }

        // Exercise both new alerts through the live capture path. Sand shares
        // the strip, while Tear adds a margin to the selected Eclipse slot.
        var client = new Size(1920, 1360);
        settings.TrackEclipse = settings.TrackTear = true;
        settings.EclipseSlot = settings.TearSlot;
        int calls = 0;
        var result = InfusionOverlay.ReadTrackers(client, settings, area =>
        {
            calls++;
            var image = new Bitmap(area.Width, area.Height, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(image))
            {
                if (area.Top == 0)
                {
                    SandTimerTest.DrawSand(g, 55);
                    SandTimerTest.Plate(g, 55, 0, 1, 6);
                    DrawStreak(g, 145);
                    SandTimerTest.Plate(g, 145, 0, 1, 5);
                }
                else
                {
                    using (var icon = EclipseReaderTest.Sample())
                        g.DrawImageUnscaled(icon, 12, 4);
                }
            }
            return image;
        });
        if (calls != 2 || result.RainOfBladesSeconds != 15 || result.SandSeconds != 16 || result.Eclipse != 1 || result.Tear != 0)
            throw new InvalidOperationException("Shared captures mixed up alerts. " + result);
    }

    // Optional local replay of the cropped 0:14 buff in both rows.
    internal static void Replay(string path)
    {
        var settings = new InfusionSettings { Enabled = true, TrackRainOfBlades = true };
        int cases = 0;
        using (var sample = new Bitmap(path))
        foreach (int height in new[] { 720, 800, 850, 900, 960, 1024, 1080, 1200, 1353, 1360, 1440, 1600, 1800, 2160 })
        foreach (int top in new[] { 6, 112 })
        foreach (var mode in new[] { InterpolationMode.NearestNeighbor, InterpolationMode.HighQualityBilinear,
            InterpolationMode.HighQualityBicubic })
        {
            double scale = height / 1360.0;
            using (var strip = new Bitmap(500, (int)Math.Ceiling(240 * scale), PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(strip))
                {
                    g.Clear(Color.Black);
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.InterpolationMode = mode;
                    g.DrawImage(sample, new Rectangle(top == 6 ? 15 : 280, (int)Math.Round(top * scale),
                        (int)Math.Round(sample.Width * scale), (int)Math.Round(sample.Height * scale)),
                        new Rectangle(Point.Empty, sample.Size), GraphicsUnit.Pixel);
                }
                var found = InfusionReader.Read(strip, height, settings);
                // A tiny timer can lose the colon. Keep the presence badge even then.
                bool legible = found.RainOfBladesSeconds == 14 || (height == 720 && found.RainOfBladesSample == -1);
                if (!found.RainOfBladesActive || !legible || found.SandSample != 0 || found.Lightning != 0 || found.Ice != 0)
                    throw new InvalidOperationException("Rain of Blades replay at " + height + "p " + mode + " read " +
                        found.RainOfBladesSample + ".");
                cases++;
            }
        }
        Console.WriteLine("Rain of Blades replay passed for {0} scaled and wrapped icons.", cases);
    }
}
