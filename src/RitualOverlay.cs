using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;

// Render onto the same non-activating, click-through window as Expedition.
internal static class RitualOverlay
{
    private static readonly Color Ice = Color.FromArgb(105, 239, 255);
    private static readonly Color Gold = Color.FromArgb(255, 209, 117);
    private static readonly Color Amber = Color.FromArgb(255, 162, 73);
    private static readonly Color Lilac = Color.FromArgb(197, 178, 242);
    private static readonly Color Quiet = Color.FromArgb(187, 192, 199);
    private static readonly Color Parchment = Color.FromArgb(255, 241, 209);

    internal static Bitmap Render(Size client, Rectangle grid, ExpeditionResult[] rows, decimal minimum,
        out Rectangle frame, bool vendor = false, string verifyKey = "Ctrl+C")
    {
        float scale = Math.Max(.62f, Math.Min(2.5f, grid.Width / 792f));
        int gap = (int)Math.Ceiling(9 * scale);
        var fresh = rows.Where(r => r.Total.HasValue && !r.Stale).OrderByDescending(r => r.Total).ToArray();
        var highlights = fresh.Where(r => vendor || r.Best || (minimum > 0 && r.Total >= minimum)).Take(3).ToArray();
        int extra = Math.Max(0, highlights.Length - 1);
        Size panel = new Size((int)(352 * scale), (int)((169 + 31 * extra) * scale));
        var card = new Rectangle(grid.Right + gap * 8, grid.Top, panel.Width, panel.Height);
        if (card.Right + gap > client.Width || card.Bottom > client.Height)
        {
            // For narrow captures only, use an unoccupied part of the board.
            card.Location = new Point(grid.Right - 2 * gap - panel.Width, grid.Top + gap * 2);
            if (!grid.Contains(card) || rows.Any(r => Rectangle.Inflate(r.Row.Bounds, gap, gap).IntersectsWith(card)))
                card = Rectangle.Empty;
        }
        frame = grid;
        if (!card.IsEmpty) frame = Rectangle.Union(grid, card);
        frame.Inflate(gap, gap);
        frame.Intersect(new Rectangle(Point.Empty, client));
        var image = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(image))
        using (var label = FontAt(13, true, scale))
        using (var small = FontAt(11, true, scale))
        using (var centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.TranslateTransform(-frame.X, -frame.Y);
            foreach (var result in rows.OrderBy(r => r.Best))
            {
                var bounds = result.Row.Bounds;
                bool best = result.Best && !result.Stale && result.Total.HasValue;
                bool valuable = best || (!result.Stale && minimum > 0 && result.Total >= minimum);
                bool verify = result.Row.Ritual.Verify;
                Color tone = result.Stale ? Amber : best ? Ice : valuable ? Gold : verify ? Lilac : Quiet;
                var rect = new RectangleF(bounds.X + 1.5f * scale, bounds.Y + 1.5f * scale,
                    bounds.Width - 3 * scale, bounds.Height - 3 * scale);
                if (valuable || result.Stale)
                {
                    using (var outline = new Pen(Color.FromArgb(best ? 235 : 172, tone), (best ? 2f : 1.3f) * scale))
                    using (var tint = new SolidBrush(Color.FromArgb(best ? 37 : 17, tone)))
                    using (var glow = new Pen(Color.FromArgb(best ? 58 : 30, tone), 5f * scale))
                    {
                        g.FillRectangle(tint, rect);
                        g.DrawRectangle(glow, rect.X, rect.Y, rect.Width, rect.Height);
                        g.DrawRectangle(outline, rect.X, rect.Y, rect.Width, rect.Height);
                    }
                    Corners(g, rect, tone, 10 * scale, 3 * scale);
                }
                string text = result.Stale ? "STALE" : result.Checking ? "…" : verify ? verifyKey :
                    result.Total.HasValue ? Format(result, true) : vendor && result.Row.Ritual.Unpriced ? "Inspect" : "No price";
                Font use = text.Length > 6 || !result.Total.HasValue ? small : label;
                float w = Math.Min(bounds.Width - 4 * scale, Math.Max(38 * scale, g.MeasureString(text, use).Width + 8 * scale));
                float h = Math.Min(20 * scale, rect.Height * .42f);
                var box = new RectangleF(rect.Left + (rect.Width - w) / 2, rect.Bottom - h - .4f * scale, w, h);
                using (var fill = new SolidBrush(best ? Color.FromArgb(9, 59, 68) :
                    valuable ? Color.FromArgb(46, 31, 14) : result.Stale ? Color.FromArgb(70, 34, 12) : Color.FromArgb(223, 10, 12, 19)))
                using (var ink = new SolidBrush(best ? Color.White : tone))
                using (var edge = new Pen(Color.FromArgb(valuable || result.Stale ? 186 : 67, tone), scale))
                {
                    g.FillRectangle(fill, box);
                    g.DrawRectangle(edge, box.Left, box.Top, box.Width, box.Height);
                    g.DrawString(text, use, ink, box, centered);
                }
            }
            if (!card.IsEmpty)
                Card(g, card, rows, highlights, fresh.Length, scale, vendor, verifyKey);
        }
        return image;
    }

    private static void Card(Graphics g, Rectangle card, ExpeditionResult[] all, ExpeditionResult[] choices,
        int priced, float scale, bool vendor, string verifyKey)
    {
        var state = g.Save();
        g.TranslateTransform(card.X, card.Y);
        g.ScaleTransform(scale, scale);
        float h = card.Height / scale;
        var face = new RectangleF(0, 0, 352, h);
        Color brass = Color.FromArgb(182, 145, 85);
        using (var shadow = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
        using (var ground = new LinearGradientBrush(face, Color.FromArgb(250, 13, 29, 36), Color.FromArgb(249, 12, 13, 20), 90))
        using (var edge = new Pen(brass, 1))
        using (var inset = new Pen(Color.FromArgb(70, brass), 1))
        {
            g.FillRectangle(shadow, -3, -3, 358, h + 7);
            g.FillRectangle(ground, face);
            g.DrawRectangle(edge, 0, 0, 352, h);
            g.DrawRectangle(inset, 4, 4, 344, h - 8);
            g.DrawLine(inset, 17, 39, 335, 39);
            g.DrawLine(inset, 17, h - 40, 335, h - 40);
            Corners(g, face, Gold, 13, 1.8f);
            // A small faceted seal beside the title.
            var seal = new[] { new PointF(26, 12), new PointF(33, 22), new PointF(26, 32), new PointF(19, 22) };
            g.DrawPolygon(edge, seal);
            using (var gem = new SolidBrush(Ice))
                g.FillPolygon(gem, new[] { new PointF(26, 17), new PointF(29, 22), new PointF(26, 27), new PointF(23, 22) });
        }
        Text(g, vendor ? "VENDOR PRICES" : "RITUAL REWARDS", 40, 8, 180, 28, 14, true, Gold);
        bool checking = all.Any(r => r.Checking);
        Text(g, checking ? all.Length + " found" : priced + " / " + all.Length + " priced",
            218, 8, 116, 28, 13, false, Quiet, true);
        int stale = all.Count(r => r.Stale), verify = all.Count(r => r.Row.Ritual.Verify);
        bool tie = all.Count(r => r.Best) > 1;
        if (checking)
        {
            Text(g, "Checking market prices…", 18, 47, 315, 40, 20, true, Ice);
            Text(g, all.Count(r => r.Checking) + " items matched by icon", 18, 85, 315, 31, 14, false, Quiet);
            Text(g, vendor ? "Keep the shop open" : "Keep Favours open", 18, h - 37, 178, 30, 13, false, Quiet);
            Text(g, "Esc to cancel", 202, h - 37, 132, 30, 13, false, Quiet, true);
            g.Restore(state);
            return;
        }
        if (choices.Length > 0)
        {
            var first = choices[0];
            string title = first.Best ? (tie ? "TIED VALUE" : priced < all.Length ? "TOP FRESH" :
                vendor ? "TOP PRICE" : "BEST VALUE") : vendor ? "MARKET PRICE" : "HIGHLIGHT";
            Text(g, first.Row.Ritual.Slot + "   /   " + title, 18, 48, 170, 31, 13, true, first.Best ? Ice : Gold);
            Text(g, Format(first, false), 172, 43, 162, 39, 25, true, first.Best ? Ice : Gold, true);
            string name = Line(first);
            Text(g, name, 18, 84, 316, 32, name.Length >= 32 ? 15 : 17, true, Parchment);
            for (int i = 1; i < choices.Length; i++)
            {
                var next = choices[i];
                int y = 119 + 31 * (i - 1);
                Color tone = next.Best ? Ice : Gold;
                Text(g, next.Row.Ritual.Slot, 18, y, 32, 26, 13, true, tone);
                Text(g, Line(next), 52, y, 198, 26, 13, false, Parchment);
                Text(g, Format(next, false), 250, y, 84, 26, 14, true, tone, true);
            }
        }
        else
        {
            Text(g, vendor && all.Length == 0 ? "No stock detected" :
                priced == 0 ? "No fresh prices" : "One priced reward", 18, 47, 315, 40, 20, true, Parchment);
            Text(g, vendor ? "Hover an item and press " + verifyKey + " to check." : "Check individual rewards before choosing.",
                18, 85, 315, 31, 14, false, Quiet);
        }
        string notice = stale > 0 ? stale + " stale" : verify > 0 ? verify + " to verify" :
            priced < all.Length ? (all.Length - priced) + " unpriced" : vendor ? "Cost excluded" : "Stack values";
        Text(g, notice, 18, h - 37, 115, 30, 13, false, stale > 0 ? Amber : verify > 0 ? Lilac : Quiet);
        Text(g, "Hover + " + verifyKey + " to verify", 134, h - 37, 200, 30, 13, false, Quiet, true);
        g.Restore(state);
    }

    private static string Line(ExpeditionResult result)
    {
        return result.Quantity > 1 ? result.Quantity + "× " + result.Name : result.Name;
    }

    internal static string Format(ExpeditionResult result, bool compact)
    {
        decimal total = result.DivineTotal ?? result.Total.Value;
        string unit = result.DivineTotal.HasValue ? " div" : " ex";
        if (total < .01m) return compact ? "<.01 ex" : "<0.01 ex";
        if (!compact && total < 10000m) return total.ToString("0.##", CultureInfo.InvariantCulture) + unit;
        decimal divisor = total >= 1000000m ? 1000000m : total >= 1000m ? 1000m : 1m;
        string suffix = (divisor == 1 ? "" : divisor == 1000 ? "k" : "M") + unit;
        decimal scaled = total / divisor;
        return scaled.ToString(scaled < 10 ? "0.##" : scaled < 100 ? "0.#" : "0", CultureInfo.InvariantCulture) + suffix;
    }

    private static Font FontAt(float pixels, bool bold, float scale)
    {
        return new Font("Segoe UI", pixels * scale, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
    }

    internal static void Text(Graphics g, string value, float x, float y, float w, float h,
        float size, bool bold, Color color, bool right = false)
    {
        using (var ink = new SolidBrush(color))
        using (var font = FontAt(size, bold, 1))
        using (var fmt = new StringFormat { LineAlignment = StringAlignment.Center,
            Alignment = right ? StringAlignment.Far : StringAlignment.Near,
            FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            g.DrawString(value, font, ink, new RectangleF(x, y, w, h), fmt);
    }

    internal static void Corners(Graphics g, RectangleF rect, Color tone, float length, float width)
    {
        using (var pen = new Pen(tone, width))
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? rect.Left : rect.Right;
                float y = i < 2 ? rect.Top : rect.Bottom;
                g.DrawLines(pen, new[] { new PointF(x + (i % 2 == 0 ? length : -length), y),
                    new PointF(x, y), new PointF(x, y + (i < 2 ? length : -length)) });
            }
    }
}
