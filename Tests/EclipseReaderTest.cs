using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal static class EclipseReaderTest
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    // Synthetic patches reproduce the light/dark layout without storing any captures.
    internal static Bitmap Sample()
    {
        var icon = new Bitmap(44, 44, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(icon))
        {
            g.Clear(Color.FromArgb(45, 84, 72));
            g.FillEllipse(Brushes.Black, 20, 1, 14, 13);
            g.FillEllipse(Brushes.PaleTurquoise, 5, 0, 13, 9);
            g.FillEllipse(Brushes.PaleTurquoise, 27, 24, 14, 18);
            g.FillRectangle(Brushes.Teal, 14, 16, 16, 17);
            g.FillRectangle(Brushes.Black, 20, 15, 4, 18);
        }
        return icon;
    }

    internal static void Run()
    {
        using (var invalid = new Bitmap(20, 25))
        using (var tiny = new Bitmap(15, 15))
            Check(EclipseReader.Read(null) == -1 && EclipseReader.Read(invalid) == -1 && EclipseReader.Read(tiny) == -1,
                "Eclipse must reject unavailable or malformed slots.");
        using (var icon = Sample())
        using (var shade = new SolidBrush(Color.FromArgb(115, Color.Black)))
        {
            Check(EclipseReader.Read(icon) == 1, "Ready Eclipse was missed.");
            using (var g = Graphics.FromImage(icon)) g.FillRectangle(shade, 0, 0, 44, 44);
            Check(EclipseReader.Read(icon) == 0, "Dim Eclipse looked ready.");
        }
        using (var icon = Sample())
        {
            using (var g = Graphics.FromImage(icon)) g.FillRectangle(Brushes.Black, 0, 0, 20, 12);
            Check(EclipseReader.Read(icon) == 0, "Covered Eclipse looked ready.");
            using (var g = Graphics.FromImage(icon)) g.Clear(Color.Turquoise);
            Check(EclipseReader.Read(icon) == 0, "A solid turquoise skill matched Eclipse.");
        }
        using (var icon = Sample())
        using (var ray = new Pen(Color.FromArgb(102, 102, 102)))
        {
            using (var g = Graphics.FromImage(icon)) g.DrawLine(ray, 22, 0, 22, 21);
            Check(EclipseReader.Read(icon) == 0, "Eclipse lit up on the final cooldown line.");
        }
        using (var icon = Sample())
        using (var shade = new SolidBrush(Color.FromArgb(185, Color.Black)))
        {
            using (var g = Graphics.FromImage(icon)) g.FillRectangle(shade, 15, 0, 7, 17);
            Check(EclipseReader.Read(icon) == 0, "Eclipse lit up with the final sector still shaded.");
        }
    }

    internal static void Replay(string readyPath, string cooldownPath)
    {
        int pairs = 0;
        using (var ready = new Bitmap(readyPath))
        using (var cooldown = new Bitmap(cooldownPath))
        foreach (int height in new[] { 480, 600, 720, 768, 800, 864, 900, 960, 1024, 1050, 1080,
            1200, 1353, 1360, 1440, 1600, 1800, 2160, 2880 })
        {
            int side = SkillBar.Area(new Size(height * 2, height), 3).Width;
            for (int x = -8; x <= 8; x++)
            for (int y = -2; y <= 2; y++)
            {
                Expect(ready, 41 + x, 42 + y, side, 1);
                Expect(cooldown, 34 + x, 34 + y, side, 0);
                pairs++;
            }
        }
        Console.WriteLine("Eclipse replay passed for {0} ready and unavailable pairs.", pairs);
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
            Check(EclipseReader.Read(icon) == expected, String.Format("Eclipse mismatch at {0},{1} size {2}.", x, y, side));
        }
    }
}
