using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal static class TearReaderTest
{
    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    // Simple strokes on a violet background. No captures are embedded.
    private static Bitmap Sample(int digit)
    {
        var icon = new Bitmap(56, 48, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(icon))
        {
            g.Clear(Color.FromArgb(80, 26, 123));
            g.FillRectangle(Brushes.Black, 8, 3, 14, 18);
            if (digit == 1)
            {
                g.FillRectangle(Brushes.White, 10, 6, 5, 3);
                g.FillRectangle(Brushes.White, 12, 6, 3, 14);
            }
            else if (digit == 2)
            {
                using (var pen = new Pen(Color.White, 2.5f))
                    g.DrawLines(pen, new[] { new Point(11, 9), new Point(12, 7), new Point(17, 7),
                        new Point(17, 11), new Point(11, 18), new Point(19, 18) });
            }
        }
        return icon;
    }

    internal static void Run()
    {
        var client = new Size(3240, 1360);
        var settings = new InfusionSettings { Enabled = true, TrackIce = false, TrackFire = false,
            TrackLightning = false, TrackFrenzy = false, TrackSand = false };
        int calls = 0;
        Func<Rectangle, Bitmap> capture = area => {
            calls++;
            Check(area == new Rectangle(2813, 1202, 56, 48), "Unexpected Tear capture area.");
            return Sample(2);
        };
        InfusionOverlay.ReadTrackers(client, settings, capture);
        Check(calls == 0, "Unchecked Tear should never read the screen.");
        settings.TrackTear = true;
        var full = InfusionOverlay.ReadTrackers(client, settings, capture);
        Check(calls == 1 && full.Tear == 2 && full.HasActiveBuff(settings), "Two Tear charges missing.");
        var one = InfusionOverlay.ReadTrackers(client, settings, area => Sample(1));
        Check(one.Tear == 1 && one != full && one.HasActiveBuff(settings), "Single charge failed to update.");
        Check(!InfusionOverlay.ReadTrackers(client, settings, area => null).HasActiveBuff(settings),
            "Missing Tear icon must clear the badge.");
        using (var empty = Sample(0))
        using (var g = Graphics.FromImage(empty))
        {
            Check(TearReader.Read(empty) == 0, "Empty Tear icon lit up.");
            using (var pen = new Pen(Color.White, 2))
                g.DrawEllipse(pen, 11, 7, 7, 11);
            Check(TearReader.Read(empty) == 0, "Zero charges lit up.");
        }
        // A thick zero has two upright strokes. Matching just the right stroke
        // previously reported one charge on the empty skill.
        using (var zero = Sample(0))
        {
            using (var g = Graphics.FromImage(zero))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillEllipse(Brushes.White, 10, 6, 12, 15);
                g.FillEllipse(Brushes.Black, 13, 8, 6, 11);
            }
            Check(TearReader.Read(zero) == 0, "The side of a thick zero was read as one Tear charge.");
        }
        using (var icon = Sample(2))
        {
            using (var g = Graphics.FromImage(icon)) g.FillRectangle(Brushes.Green, 0, 22, 56, 26);
            Check(TearReader.Read(icon) == 0, "Digit on another skill matched.");
            settings.TrackShroud = settings.TrackGlory = true;
            settings.GlorySlot = settings.ShroudSlot = settings.TearSlot;
            using (var sample = Sample(2))
            using (var square = sample.Clone(new Rectangle(12, 4, 44, 44), sample.PixelFormat))
                settings.GloryReference = GloryReader.Learn(square);
            var shared = InfusionOverlay.ReadTrackers(client, settings, capture);
            Check(calls == 2 && shared.Tear == 2 && shared.Glory == 1 && shared.Shroud == 0,
                "Shared slot should use one capture and retain Glory calibration.");
        }
        settings.Enabled = false;
        InfusionOverlay.ReadTrackers(client, settings, capture);
        Check(calls == 2, "Disabled tracking captured the Tear slot.");
    }

    internal static void Replay(string onePath, string twoPath, string zeroPath = null, string secondZeroPath = null)
    {
        int cases = ReplaySlot(onePath, 1) + ReplaySlot(twoPath, 2);
        if (zeroPath != null) cases += ReplaySlot(zeroPath, 0);
        if (secondZeroPath != null) cases += ReplaySlot(secondZeroPath, 0);
        Console.WriteLine("Tear replay passed for {0} counter samples and both neighbouring slots.", cases);
    }

    private static int ReplaySlot(string path, int expected)
    {
        using (var source = new Bitmap(path))
        {
            if (expected == 1) return ReplaySlot(source, 145, 45, expected);
            if (expected == 2) return ReplaySlot(source, 142, 56, expected);
            // Check both zero-charge crops at their actual HUD anchors.
            // Reject unknown crops so a blank region cannot pass as zero.
            if (source.Size == new Size(234, 91)) return ReplaySlot(source, 129, 45, 0);
            if (source.Size == new Size(1551, 799)) return ReplaySlot(source, 1457, 760, 0);
            throw new ArgumentException("Unrecognised zero-charge crop size " + source.Size);
        }
    }

    private static int ReplaySlot(Bitmap source, int cx, int cy, int expected)
    {
        int cases = 0;
        foreach (int height in new[] { 480, 540, 600, 720, 768, 800, 864, 900, 960, 1024, 1050,
            1080, 1200, 1353, 1360, 1440, 1600, 1800, 2160, 2880 })
        {
            var area = TearReader.Area(SkillBar.Area(new Size(height * 2, height), SkillBar.UpperMiddle));
            for (int x = -8; x <= 8; x++)
            for (int y = -2; y <= 2; y++)
            {
                Expect(source, cx + x, cy + y, area.Size, expected);
                cases++;
            }
            foreach (int offset in new[] { -64, 64 })
                Expect(source, cx + offset, cy, area.Size, 0);
        }
        return cases;
    }

    private static void Expect(Bitmap source, int x, int y, Size size, int expected)
    {
        using (var icon = new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb))
        {
            using (var g = Graphics.FromImage(icon))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(source, new Rectangle(Point.Empty, size), x - 34, y - 26, 56, 48, GraphicsUnit.Pixel);
            }
            int actual = TearReader.Read(icon);
            Check(actual == expected, String.Format(
                "Expected Tear {0}, got {1} at {2},{3} in {4}.", expected, actual, x, y, size));
        }
    }
}
