using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;

internal static class RitualVisibilityTest
{
    internal static void Run()
    {
        foreach (int pitch in new[] { 22, 41, 72 })
        foreach (bool vendor in new[] { false, true })
        {
            var board = new RitualGrid { IsVendor = vendor };
            board.Bounds = new Rectangle(37, 51, pitch * 12, pitch * board.RowCount);
            int columns = pitch == 41 ? 12 : 3;
            board.Items = Enumerable.Range(0, board.RowCount * columns).Select(i =>
                new Rectangle(board.Bounds.X + (i % columns) * pitch, board.Bounds.Y + (i / columns) * pitch, pitch, pitch)).ToArray();
            using (var screen = new Bitmap(board.Bounds.Right + 480, board.Bounds.Bottom + 5))
            {
                using (Graphics g = Graphics.FromImage(screen))
                {
                    g.Clear(Color.FromArgb(7, 6, 6));
                    foreach (Rectangle item in board.Items)
                        g.FillEllipse(Brushes.Peru, Rectangle.Inflate(item, -pitch / 5, -pitch / 5));
                }
                // Large items can obscure the points sampled on seams.
                TestCapture(screen, board, columns == 12);
                using (Graphics g = Graphics.FromImage(screen))
                using (var seam = new Pen(Color.FromArgb(36, 28, 20)))
                {
                    for (int x = board.Bounds.Left; x < board.Bounds.Right; x += pitch)
                        g.DrawLine(seam, x, board.Bounds.Top, x, board.Bounds.Bottom);
                    for (int y = board.Bounds.Top; y < board.Bounds.Bottom; y += pitch)
                        g.DrawLine(seam, board.Bounds.Left, y, board.Bounds.Right, y);
                }
                TestCapture(screen, board, columns == 12);

                // Identical bronze lines after a reroll, completely new rewards.
                RitualVisibility watch = RitualVisibility.Create(screen, board);
                using (Graphics g = Graphics.FromImage(screen))
                    foreach (Rectangle item in board.Items)
                        g.FillEllipse(Brushes.DodgerBlue, Rectangle.Inflate(item, -pitch / 5, -pitch / 5));
                using (Bitmap patch = screen.Clone(watch.Bounds, PixelFormat.Format32bppArgb))
                {
                    Check(!watch.Matches(patch), "Prices survived a reroll.");
                    // Scenery close to the artwork's color can be inside the
                    // best-item tint tolerance, but has no matching grid.
                    using (Graphics g = Graphics.FromImage(patch))
                        g.Clear(Color.FromArgb(176, 108, 38));
                    Check(!watch.Matches(patch), "Similar background colors retained prices.");
                }
            }
        }
    }

    internal static void TestCapture(Bitmap image, RitualGrid board, bool highlightAll = false)
    {
        RitualVisibility watch = RitualVisibility.Create(image, board);
        Check(watch != null, "Missing grid samples.");
        Rectangle bounds = watch.Bounds;
        using (Bitmap patch = image.Clone(bounds, PixelFormat.Format32bppArgb))
        {
            Check(watch.Matches(patch), "Original grid rejected.");
            using (Graphics g = Graphics.FromImage(patch))
                g.DrawImageUnscaled(image, -bounds.X + 7, -bounds.Y);
            Check(!watch.Matches(patch), "Moved grid retained.");
            using (Graphics g = Graphics.FromImage(patch))
            {
                g.Clear(Color.Black);
                g.DrawImageUnscaled(image, -bounds.X, -bounds.Y);
                // A tooltip above a hovered item obscures the header and part of the board.
                g.FillRectangle(Brushes.Black, bounds.Width / 3, 0, bounds.Width * 2 / 3, bounds.Height / 2);
                if (board.Items.Length > 0)
                {
                    Rectangle hover = board.Items[0];
                    hover.Offset(-bounds.X, -bounds.Y);
                    g.FillRectangle(Brushes.DarkGreen, hover);
                }
            }
            Rectangle frame;
            var rows = board.Items.Select((item, i) => new ExpeditionResult
            {
                Row = new ExpeditionRow(item, "", new RitualItem { Slot = "A1", Verify = !highlightAll && i != 0 }),
                Best = i == 0, Name = "Test reward", Total = i == 0 || highlightAll ? 10m : (decimal?)null
            }).ToArray();
            using (Bitmap labels = RitualOverlay.Render(image.Size, board.Bounds, rows, 1, out frame, board.IsVendor))
            {
                using (Graphics g = Graphics.FromImage(patch))
                    g.DrawImageUnscaled(labels, frame.X - bounds.X, frame.Y - bounds.Y);
                Check(watch.Matches(patch), "Hover, tooltip or badges rejected an open panel.");
                using (Graphics g = Graphics.FromImage(patch))
                {
                    g.Clear(Color.FromArgb(31, 25, 19));
                    g.DrawImageUnscaled(labels, frame.X - bounds.X, frame.Y - bounds.Y);
                }
                Check(!watch.Matches(patch), "Overlay alone kept prices visible after closing.");
            }
        }
    }

    private static void Check(bool condition, string text)
    {
        if (!condition) throw new Exception("Ritual visibility. " + text);
    }
}
