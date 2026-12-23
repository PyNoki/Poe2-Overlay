using System;
using System.Drawing;

internal static class RitualGroupingTest
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        foreach (int pitch in new[] { 20, 41, 67, 96 })
        {
            var bounds = new Rectangle(103, 88, 12 * pitch, 10 * pitch);
            var item = new Rectangle(2 * pitch, 3 * pitch, 2 * pitch, 3 * pitch);
            var point = new Point(bounds.X + item.Right - 2, bounds.Y + item.Bottom - 2);
            using (var patch = new Bitmap(bounds.Width, bounds.Height))
            using (var green = new SolidBrush(Color.FromArgb(4, 29, 3)))
            using (var blue = new SolidBrush(Color.FromArgb(3, 3, 30)))
            using (var blade = new Pen(Color.Gray, pitch / 4))
            {
                using (var g = Graphics.FromImage(patch))
                {
                    g.Clear(Color.Black);
                    g.FillRectangle(blue, 0, item.Top, item.Left, item.Height);
                    g.FillRectangle(blue, item.Left, item.Bottom, item.Width, pitch);
                    g.FillRectangle(green, item);
                    g.DrawLine(blade, item.Left, item.Bottom, item.Right, item.Top);
                    for (int y = item.Top; y < item.Bottom; y += pitch)
                        for (int x = item.Left; x < item.Right; x += pitch)
                            g.FillRectangle(Brushes.Black, x, y + pitch * 2 / 3, pitch, pitch / 3);
                    g.FillRectangle(Brushes.Purple, item.Right - pitch / 2, item.Bottom - pitch / 2, pitch / 2, pitch / 2);
                }
                Rectangle expected = item;
                expected.Offset(bounds.Location);
                Check(RitualGrid.HoveredItem(patch, bounds, point) == expected, "Fragmented Ritual weapon");
                Check(RitualGrid.HoveredItem(patch, bounds, new Point(expected.Left - 1, expected.Top)).IsEmpty,
                    "Copied adjacent stack attributed to the highlighted weapon");
                using (var g = Graphics.FromImage(patch))
                    g.FillRectangle(green, item.Left - pitch, item.Top, pitch, pitch);
                Check(RitualGrid.HoveredItem(patch, bounds, point).IsEmpty, "Ambiguous highlight accepted");
                using (var g = Graphics.FromImage(patch))
                    g.Clear(Color.Black);
                Check(RitualGrid.HoveredItem(patch, bounds, point).IsEmpty, "Highlight found on a closed board");
                var corner = new Rectangle(patch.Width - pitch, patch.Height - pitch, pitch, pitch);
                using (var g = Graphics.FromImage(patch))
                    g.FillRectangle(green, corner);
                corner.Offset(bounds.Location);
                Check(RitualGrid.HoveredItem(patch, bounds, new Point(bounds.Right - 1, bounds.Bottom - 1)) == corner,
                    "Single stack in the last Ritual cell");
                Check(RitualGrid.HoveredItem(patch, bounds, new Point(bounds.Right, bounds.Bottom)).IsEmpty,
                    "Pointer outside the Ritual grid");
            }
        }
    }

    // Optional cropped replay with the tooltip covering the Tribute header.
    internal static void Replay(string path)
    {
        var bounds = new Rectangle(98, 155, 495, 412);
        var expected = Rectangle.FromLTRB(181, 279, 263, 402);
        using (var image = new Bitmap(path))
        using (var patch = image.Clone(bounds, image.PixelFormat))
        {
            Check(RitualGrid.HoveredItem(patch, bounds, new Point(216, 386)) == expected,
                "Copied Ritual sword did not span C4 through D6");
            Check(RitualGrid.HoveredItem(patch, bounds, new Point(190, 288)) == expected,
                "Missing upper-left cell of the Ritual sword");
        }
    }
}
