using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;

internal sealed class ExpeditionOverlay : GameOverlay
{
    internal string VerifyKey { get; set; }

    public ExpeditionOverlay() : base("PoE2 Expedition rewards") { VerifyKey = "Ctrl+C"; }

    internal void Present(Rectangle client, ExpeditionResult[] rows, RitualGrid ritual = null, decimal minimum = 0,
        StashGrid stash = null, GroundLoot ground = null, string progress = null)
    {
        Rectangle frame;
        using (Bitmap image = ground != null ? GroundOverlay.Render(client.Size, ground, rows, out frame) :
            stash != null ? StashOverlay.Render(client.Size, stash.Bounds, rows, out frame, stash, VerifyKey) :
            ritual == null ? Render(client.Size, rows, out frame, progress) :
            RitualOverlay.Render(client.Size, ritual.Bounds, rows, minimum, out frame, ritual.IsVendor, VerifyKey))
        {
            frame.Offset(client.Location);
            PaintLayer(image, frame.Location, 255);
        }
        if (!Visible)
            Show();
    }

    internal static Bitmap Render(Size client, ExpeditionResult[] rows, out Rectangle frame, string progress = null)
    {
        Rectangle list = rows.Select(r => r.Row.Bounds).Aggregate(Rectangle.Union);
        float scale = Math.Max(.66f, Math.Min(2.5f, list.Width / 620f));
        int margin = (int)Math.Ceiling(6 * scale);
        bool hasTrade = rows.Any(r => r.Lookup != null || r.Sellers > 0 || r.UnitOnly);
        int width = (int)Math.Ceiling((hasTrade ? 198 : 183) * scale);
        int gap = (int)Math.Ceiling(8 * scale);
        if (rows.Length > 5 && list.Right + list.Width / 10 + width + margin <= client.Width)
            gap = list.Width / 10;
        bool outside = list.Right + gap + width + margin <= client.Width;
        int badgeX = outside ? list.Right + gap : list.Left + gap;
        int hint = hasTrade && outside && list.Bottom + 46 * scale < client.Height ? (int)(40 * scale) : 0;
        frame = Rectangle.FromLTRB(Math.Max(0, list.Left - margin), Math.Max(0, list.Top - margin),
            Math.Min(client.Width, Math.Max(list.Right, badgeX + width) + margin),
            Math.Min(client.Height, list.Bottom + margin + hint));
        bool incomplete = rows.Any(r => r.Stale || !r.Total.HasValue || r.Sellers == 1);
        bool tied = rows.Count(r => r.Best && !r.Stale) > 1;
        var image = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(image))
        using (var priceFont = new Font("Segoe UI", 17 * scale, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var tagFont = new Font("Segoe UI", Math.Max(10, 13 * scale), FontStyle.Bold, GraphicsUnit.Pixel))
        using (var noteFont = new Font("Segoe UI", 15 * scale, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap })
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.TranslateTransform(-frame.Left, -frame.Top);
            if (hint > 0)
            {
                var box = new RectangleF(badgeX, list.Bottom + margin, width, hint - margin);
                using (var shape = Rounded(box, 7 * scale))
                using (var fill = new SolidBrush(Color.FromArgb(242, 12, 20, 30)))
                using (var ink = new SolidBrush(Color.FromArgb(214, 227, 244)))
                {
                    g.FillPath(fill, shape);
                    int priced = rows.Count(r => r.Sellers > 0 && !r.Stale);
                    string caption = progress ?? (priced > 0 ? "≈ Listed prices" :
                        rows.Any(r => r.Lookup == "Trade off") ? "Bulk prices only" :
                        rows.Any(r => r.Lookup == "Rate limit") ? "Trade limit reached" : "No fresh gem asks");
                    g.DrawString(caption, tagFont, ink, box, format);
                    if (progress != null)
                    {
                        int count = rows.Count(r => r.Lookup != null || r.Sellers > 0);
                        int done = count - rows.Count(r => r.Checking);
                        using (var pen = new Pen(Color.FromArgb(95, 233, 255), Math.Max(2f, scale * 2)))
                            if (count > 0 && done > 0)
                                g.DrawLine(pen, box.Left + margin, box.Bottom - 1,
                                    box.Left + margin + (box.Width - 2 * margin) * done / count, box.Bottom - 1);
                    }
                }
            }
            foreach (var row in rows)
            {
                Rectangle box = row.Row.Bounds;
                float h = Math.Min(box.Height - 3, 40 * scale);
                var badge = new RectangleF(badgeX, box.Top + (box.Height - h) / 2, width, h);
                Color cyan = Color.FromArgb(95, 233, 255);
                Color gold = Color.FromArgb(255, 214, 139);
                Color amber = Color.FromArgb(255, 180, 65);
                bool best = row.Best && !row.Stale && row.Total.HasValue;
                if (best)
                {
                    var bounds = new RectangleF(box.Left, box.Top, box.Width, box.Height);
                    using (var path = Rounded(bounds, 7 * scale))
                    using (var shadow = new Pen(Color.FromArgb(205, 4, 25, 33), 5 * scale))
                    using (var border = new Pen(cyan, 2.6f * scale))
                    using (var tint = new SolidBrush(Color.FromArgb(38, cyan)))
                    {
                        g.FillPath(tint, path);
                        g.DrawPath(shadow, path);
                        g.DrawPath(border, path);
                    }
                }
                using (var path = Rounded(badge, 8 * scale))
                using (var fill = new SolidBrush(row.Stale ? Color.FromArgb(255, 52, 29, 10) :
                    best ? Color.FromArgb(255, 7, 39, 49) : Color.FromArgb(255, 17, 18, 24)))
                using (var line = new Pen(row.Stale ? amber : best ? cyan : Color.FromArgb(161, 144, 118, 81), scale * 1.5f))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(line, path);
                }
                bool gem = row.GemKind != null && (row.Sellers > 0 || row.Lookup != null);
                if (best || row.Stale || gem || row.UnitOnly)
                {
                    bool support = row.GemKind != null && row.GemKind.IndexOf("support", StringComparison.OrdinalIgnoreCase) >= 0;
                    string text = row.Stale ? "STALE" : row.UnitOnly ? "PILE" : best ?
                        (incomplete ? (tied ? "FRESH TIE" : "TOP FRESH") : tied ? "TIE" : "BEST") :
                        row.Sellers == 1 ? "1 ASK" : row.GemLevel.HasValue ? "LV " + row.GemLevel :
                        support ? "SUPPORT" : "ANY LV";
                    float tagWidth = (row.Stale ? 64 : row.UnitOnly ? 55 : best && incomplete ? 91 : gem ? 78 : 53) * scale;
                    var tag = new RectangleF(badge.X, badge.Y, tagWidth, h);
                    Color accent = row.Stale || row.Sellers == 1 ? amber : best ? cyan : row.GemLevel.HasValue ? gold :
                        support ? Color.FromArgb(202, 172, 255) : row.UnitOnly ? Color.FromArgb(137, 225, 187) : cyan;
                    using (var ink = new SolidBrush(accent))
                    using (var bar = new Pen(Color.FromArgb(135, accent), scale))
                    {
                        g.DrawString(text, tagFont, ink, tag, format);
                        g.DrawLine(bar, tag.Right, tag.Y + 8 * scale, tag.Right, tag.Bottom - 8 * scale);
                    }
                    badge.X += tagWidth;
                    badge.Width -= tagWidth;
                }
                string value = row.Total.HasValue ? (row.Sellers > 0 ? "≈ " : "") + Format(row.Total.Value) :
                    row.UnitOnly && row.UnitPrice.HasValue ? Format(row.UnitPrice.Value) + "/ea" :
                    row.Lookup ?? (row.Source == "Unreadable" ? "Text unclear" : "No quote");
                Font font = row.Stale || !row.Total.HasValue || value.Length * 10 * scale > badge.Width ? noteFont : priceFont;
                using (var ink = new SolidBrush(row.Stale ? Color.FromArgb(225, 196, 162) : best ? Color.White :
                    row.Total.HasValue || row.UnitPrice.HasValue ? gold : row.Lookup == "Checking" ? cyan : Color.LightGray))
                    g.DrawString(value, font, ink, badge, format);
            }
        }
        return image;
    }

    private static string Format(decimal amount)
    {
        if (amount < .01m)
            return "<0.01 ex";
        string suffix = " ex";
        if (amount >= 1000000m) { amount /= 1000000m; suffix = "M ex"; }
        else if (amount >= 10000m) { amount /= 1000m; suffix = "k ex"; }
        return amount.ToString("0.##", CultureInfo.InvariantCulture) + suffix;
    }

    private static GraphicsPath Rounded(RectangleF box, float radius)
    {
        float d = Math.Min(radius * 2, box.Height);
        var path = new GraphicsPath();
        path.AddArc(box.X, box.Y, d, d, 180, 90);
        path.AddArc(box.Right - d, box.Y, d, d, 270, 90);
        path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90);
        path.AddArc(box.X, box.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
