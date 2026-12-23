using System;
using System.Drawing;
using System.Drawing.Imaging;

internal static class FrenzyReaderTest
{
    // A simplified ring and two highlights, independent of the game's artwork.
    private static void DrawIcon(Graphics g, int x, bool green)
    {
        g.Clear(Color.FromArgb(24, 32, 9));
        using (var brush = new SolidBrush(green ? Color.FromArgb(62, 152, 0) : Color.DarkRed))
            g.FillEllipse(brush, x - 20, 24, 40, 40);
        g.FillEllipse(Brushes.Black, x - 8, 36, 16, 16);
        g.FillEllipse(Brushes.Yellow, x - 16, 43, 10, 12);
        g.FillEllipse(Brushes.Yellow, x - 12, 49, 9, 7);
        g.FillEllipse(Brushes.Yellow, x + 9, 32, 9, 13);
        g.FillRectangle(Brushes.Black, x - 20, 67, 41, 18);
        g.FillRectangle(Brushes.White, x - 14, 89, 28, 4); // Timer row.
    }

    private static void Expect(Bitmap strip, int count, bool enabled = true)
    {
        var actual = InfusionReader.Read(strip, 1360, enabled);
        if (actual != new InfusionStacks(0, 0, 0, count))
            throw new InvalidOperationException("Expected Frenzy " + count + ", read " + actual);
    }

    internal static void Run()
    {
        var size = InfusionReader.StripSize(new Size(1920, 1360), false);
        using (var wrapped = new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb))
        {
            using (var g = Graphics.FromImage(wrapped))
            {
                g.TranslateTransform(0, 105);
                DrawIcon(g, 55, true);
                g.DrawLine(Pens.Gray, 35, 72, 75, 72);
            }
            Expect(wrapped, 1);
            Expect(wrapped, 0, false);
        }
        using (var strip = new Bitmap(1920, 94, PixelFormat.Format24bppRgb))
        foreach (int x in new[] { 55, 430, 1865 })
        {
            using (var g = Graphics.FromImage(strip))
                DrawIcon(g, x, true);
            Expect(strip, -1); // Present but unreadable.
            using (var g = Graphics.FromImage(strip))
            {
                g.FillRectangle(Brushes.White, x, 70, 2, 11);
                g.FillRectangle(Brushes.White, x - 2, 71, 4, 2);
            }
            Expect(strip, 1);
            Expect(strip, 0, false);
            using (var g = Graphics.FromImage(strip))
            {
                DrawIcon(g, x, true);
                g.DrawLine(Pens.Gray, x - 20, 72, x + 20, 72);
            }
            Expect(strip, 1);
            using (var g = Graphics.FromImage(strip))
            {
                DrawIcon(g, x, true);
                using (var pen = new Pen(Color.White, 2))
                    g.DrawLines(pen, new[] { new Point(x - 3, 72), new Point(x - 2, 70), new Point(x + 2, 70),
                        new Point(x + 3, 73), new Point(x - 3, 80), new Point(x + 4, 80) });
            }
            Expect(strip, 2);
            using (var g = Graphics.FromImage(strip))
            {
                DrawIcon(g, x, false);
                g.DrawLine(Pens.Gray, x - 20, 72, x + 20, 72);
            }
            Expect(strip, 0);
        }
    }
}
