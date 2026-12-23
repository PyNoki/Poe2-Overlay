using System;
using System.Drawing;

internal static class GloryReaderTest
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
            Rectangle previous = Rectangle.Empty;
            for (int slot = 0; slot < 8; slot++)
            {
                Rectangle area = GloryReader.Area(client, slot);
                Check(area.Width > 0 && new Rectangle(Point.Empty, client).Contains(area), "Glory capture outside client.");
                if (slot == 5)
                    Check(area.Bottom < previous.Top, "Upper row overlaps lower row.");
                else
                    Check(area.Left >= previous.Right, "Skill slots out of order.");
                previous = area;
            }
            int side = previous.Width;
            using (var icon = new Bitmap(side, side))
            {
                using (var g = Graphics.FromImage(icon))
                {
                    g.Clear(Color.FromArgb(40, 20, 10));
                    g.FillRectangle(Brushes.Gold, 0, 0, side / 2, side);
                }
                string reference = GloryReader.Learn(icon);
                Check(!String.IsNullOrEmpty(reference) && GloryReader.Read(icon, reference) == 1, "Ready skill not recognized.");
                Check(GloryReader.Read(icon, null) == -1 && GloryReader.Read(icon, new string('?', reference.Length)) == -1,
                    "Invalid Glory reference accepted.");
                using (var g = Graphics.FromImage(icon))
                using (var dim = new SolidBrush(Color.FromArgb(128, 107, 0)))
                {
                    g.Clear(Color.FromArgb(20, 10, 5));
                    g.FillRectangle(dim, 0, 0, side / 2, side);
                }
                Check(GloryReader.Read(icon, reference) == 0, "Dim skill should be inactive.");
                using (var g = Graphics.FromImage(icon))
                    g.Clear(Color.CornflowerBlue);
                Check(GloryReader.Read(icon, reference) == -1, "Another skill was accepted.");
                Check(GloryReader.Learn(icon) == null, "Blank slot learned.");
                using (var g = Graphics.FromImage(icon))
                    g.Clear(Color.Black);
                Check(GloryReader.Read(icon, reference) == -1, "Covered skill was accepted.");
            }
        }
    }
}
