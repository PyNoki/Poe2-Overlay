using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal static class ShroudReaderTest
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    // A silver field, dark centre and uneven highlights. No game assets.
    private static Bitmap Sample()
    {
        var result = new Bitmap(44, 44, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(result))
        {
            g.Clear(Color.Gray);
            g.FillRectangle(Brushes.Silver, 3, 2, 13, 9);
            g.FillRectangle(Brushes.DarkGray, 3, 9, 8, 14);
            g.FillRectangle(Brushes.DarkGray, 28, 9, 13, 25);
            g.FillRectangle(Brushes.Gray, 16, 1, 15, 16);
            g.FillRectangle(Brushes.DimGray, 10, 16, 23, 11);
            g.FillRectangle(Brushes.Black, 17, 22, 16, 12);
            g.FillRectangle(Brushes.Black, 18, 34, 10, 8);
        }
        return result;
    }

    internal static void Run()
    {
        var client = new Size(3240, 1360);
        var settings = new InfusionSettings
        {
            Enabled = true, TrackShroud = true,
            TrackIce = false, TrackFire = false, TrackLightning = false, TrackFrenzy = false, TrackSand = false
        };
        var ready = InfusionOverlay.ReadTrackers(client, settings, area =>
        {
            Check(area == new Rectangle(2889, 1206, 44, 44), "Unexpected upper-right skill position.");
            return Sample();
        });
        Check(ready.Shroud == 1 && ready.HasActiveBuff(settings), "Ready Shroud alone should light up.");
        settings.TrackGlory = true;
        settings.GlorySlot = settings.ShroudSlot;
        using (var icon = Sample())
        {
            settings.GloryReference = GloryReader.Learn(icon);
            var shared = InfusionOverlay.ReadTrackers(client, settings, area => Sample());
            Check(shared.Shroud == 1 && shared.Glory == 1, "Shared slot must reach both readers.");
            using (var g = Graphics.FromImage(icon))
            using (var ray = new Pen(Color.FromArgb(102, 102, 102)))
                g.DrawLine(ray, 22, 0, 22, 21);
            Check(ShroudReader.Read(icon) == 0, "The last cooldown line lit the badge early.");
        }
        using (var icon = Sample())
        using (var shade = new SolidBrush(Color.FromArgb(185, Color.Black)))
        {
            using (var g = Graphics.FromImage(icon)) g.FillRectangle(shade, 15, 0, 7, 17);
            Check(ShroudReader.Read(icon) == 0, "The shaded final sector lit the badge early.");
            using (var g = Graphics.FromImage(icon)) g.Clear(Color.Gray);
            Check(ShroudReader.Read(icon) == 0, "Blank icon matched Shroud.");
            using (var g = Graphics.FromImage(icon)) g.Clear(Color.CornflowerBlue);
            Check(ShroudReader.Read(icon) == 0, "Another skill matched Shroud.");
        }
        Check(!InfusionOverlay.ReadTrackers(client, settings, area => null).HasActiveBuff(settings),
            "Missing skill slot left the badge lit.");
    }

    // Optional offline replay of the original cropped skill bar and cooldown.
    internal static void Replay(string readyPath, string cooldownPath)
    {
        int cases = 0;
        using (var ready = new Bitmap(readyPath))
        using (var cooldown = new Bitmap(cooldownPath))
        foreach (int height in new[] { 480, 600, 720, 768, 800, 864, 900, 960, 1024, 1050, 1080,
            1200, 1353, 1360, 1440, 1600, 1800, 2160, 2880 })
        {
            int side = SkillBar.Area(new Size(height * 2, height), SkillBar.UpperRight).Width;
            for (int x = -8; x <= 8; x++)
            for (int y = -2; y <= 2; y++)
            {
                Expect(ready, 301 + x, 49 + y, side, 1);
                Expect(cooldown, 54 + x, 47 + y, side, 0);
                cases++;
            }
            for (int i = 0; i < 5; i++) Expect(ready, 43 + 64 * i, 131, side, 0);
            for (int i = 0; i < 2; i++) Expect(ready, 172 + 64 * i, 49, side, 0);
        }
        Console.WriteLine("Shroud replay passed for {0} ready/cooldown pairs and the other seven slots.", cases);
    }

    private static void Expect(Bitmap source, int x, int y, int side, int expected)
    {
        using (var icon = new Bitmap(side, side, PixelFormat.Format24bppRgb))
        {
            using (var g = Graphics.FromImage(icon))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(source, new Rectangle(0, 0, side, side), x - 22, y - 22, 44, 44, GraphicsUnit.Pixel);
            }
            Check(ShroudReader.Read(icon) == expected, String.Format("Shroud mismatch at {0},{1} size {2}.", x, y, side));
        }
    }
}
