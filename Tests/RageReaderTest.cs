using System;
using System.Drawing;
using System.Drawing.Imaging;

internal static class RageReaderTest
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        foreach (Size client in new[] { new Size(640, 480), new Size(1280, 720), new Size(1920, 1080),
                                        new Size(3240, 1360), new Size(3840, 2160) })
        {
            Rectangle area = RageReader.Area(client);
            Check(!area.IsEmpty && new Rectangle(Point.Empty, client).Contains(area), "Rage capture outside client.");
            using (var bar = new Bitmap(area.Width, area.Height, PixelFormat.Format24bppRgb))
            {
                double scale = client.Height / 1360.0;
                int width = (int)Math.Round(290 * scale);
                int left = client.Width - area.Left - (int)Math.Round(588 * scale);
                int bottom = client.Height - area.Top;
                int top = bottom - (int)Math.Round(185 * scale);
                int thickness = (int)Math.Round(6 * scale);
                using (var g = Graphics.FromImage(bar))
                    g.Clear(Color.DarkRed);
                Check(RageReader.Read(bar, client, 30) == -1, "No frame on solid red.");
                foreach (int rage in new[] { 0, 1, 7, 15, 29, 30 })
                foreach (bool reverse in new[] { false, true })
                {
                    int length = (int)Math.Round(width * rage / 30.0);
                    int start = left + (reverse ? width - length : 0);
                    using (var g = Graphics.FromImage(bar))
                    {
                        g.Clear(Color.FromArgb(43, 41, 39));
                        g.FillRectangle(Brushes.Gray, left, bottom - (int)Math.Round(189 * scale), width, 1);
                        if (length > 0)
                            g.FillRectangle(Brushes.DarkRed, start, top, length, thickness);
                    }
                    int actual = RageReader.Read(bar, client, 30);
                    Check(actual == rage, "Expected " + rage + " Rage at " + client.Height + "p, read " + actual);
                    if (rage == 30)
                        Check(RageReader.Read(bar, client, 200) == 200, "Rage maximum ignored.");
                }
                using (var g = Graphics.FromImage(bar))
                    g.FillRectangle(Brushes.Black, left + width / 3, top, width / 3, thickness);
                Check(RageReader.Read(bar, client, 30) == -1, "Accepted a broken Rage bar.");
                using (var g = Graphics.FromImage(bar))
                {
                    g.FillRectangle(Brushes.Black, 0, top, bar.Width, thickness);
                    g.FillRectangle(Brushes.Red, left + width / 3, top, width / 3, thickness);
                }
                Check(RageReader.Read(bar, client, 30) == -1, "Accepted a floating red patch.");
                Check(RageReader.Read(bar, client, 0) == -1, "Accepted a zero maximum.");
            }
        }
    }
}
