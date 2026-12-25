using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;

// Click-through value summary next to the visible stash panel.
internal static class StashOverlay
{
    private static readonly Color Ice = Color.FromArgb(112, 242, 246);
    private static readonly Color Gold = Color.FromArgb(255, 213, 136);
    private static readonly Color Ink = Color.FromArgb(237, 240, 244);
    private static readonly Color Quiet = Color.FromArgb(183, 199, 210);
    private static readonly Color Amber = Color.FromArgb(255, 167, 82);
    private static readonly Color Lilac = Color.FromArgb(219, 186, 255);

    internal static Bitmap Render(Size client, Rectangle grid, ExpeditionResult[] rows, out Rectangle frame,
        StashGrid stash = null, string verifyKey = "Ctrl+C")
    {
        var value = new StashValue(rows);
        string kind = stash == null ? "Runes" : stash.Kind;
        bool gems = kind == "Gem";
        var highlights = gems ? value.GemGroups() : value.Priced;
        float scale = grid.Width / (gems ? 724f : 801f);
        const int width = 388;
        int height = 207 + Math.Min(3,highlights.Length) * 32;
        // The summary has room to use the screen's scale even when the
        // player has shrunk the stash. Keep the slot markers on the grid.
        float cardScale = Math.Max(scale, Math.Max(1f, client.Height / 1080f));
        int gap = (int)Math.Ceiling(16 * scale);
        float beside = (client.Width - grid.Right - gap - 8) / (float)width;
        if (beside >= .8f) cardScale = Math.Min(cardScale, beside);
        cardScale = Math.Min(cardScale, Math.Min(client.Width / (width + 12f), client.Height / (height + 12f)));
        int w = (int)Math.Ceiling(width * cardScale), h = (int)Math.Ceiling(height * cardScale);
        int x = Math.Min(grid.Right + (int)(scale * 306), client.Width - w - 8);
        int y = Math.Min(grid.Top + (int)(scale * 85), client.Height - h - 8);
        if (x < grid.Right + gap)
        {
            if (grid.Bottom + gap + h + 8 <= client.Height) y = grid.Bottom + gap;
            else if (grid.Top >= h + gap + 8) y = grid.Top - h - gap;
        }
        var card = new Rectangle(Math.Max(0,x), Math.Max(0,y), w, h);
        bool compact = scale < .82f;
        frame = Rectangle.Union(card, grid);
        frame.Inflate(6,6);
        frame.Intersect(new Rectangle(Point.Empty, client));
        var layer = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(layer))
        using (var font = new Font("Segoe UI", Math.Max(11, 13 * scale), FontStyle.Bold, GraphicsUnit.Pixel))
        using (var marker = new Font("Segoe UI", 13, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var centered = StringFormat.GenericTypographic)
        {
            centered.Alignment = centered.LineAlignment = StringAlignment.Center;
            centered.FormatFlags |= StringFormatFlags.NoWrap;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.TranslateTransform(-frame.X, -frame.Y);
            if (gems) DrawLevels(g,stash,rows,scale);
            foreach (var r in rows)
            {
                if (r.Row.Bounds.IsEmpty || (gems && r.Total.HasValue && !r.Stale)) continue;
                bool check = r.Row.Ritual.Verify;
                string label = check ? (compact ? "?" : verifyKey) : r.Stale ? "STALE" :
                    r.Total.HasValue ? RitualOverlay.Format(r,true) : "No price";
                bool best = r.Best && !r.Stale;
                bool top = value.Priced.Take(3).Contains(r);
                Color tone = check ? Lilac : r.Stale ? Amber : best ? Ice : top ? Gold : Quiet;
                var slot = (RectangleF)r.Row.Bounds;
                slot.Inflate(-4*scale,-4*scale);
                if (top || r.Stale)
                {
                    using (var pen = new Pen(Color.FromArgb(190,tone),1.3f*scale))
                    using (var brush = new SolidBrush(Color.FromArgb(20,tone)))
                    {
                        g.FillRectangle(brush,slot);
                        g.DrawRectangle(pen,slot.X,slot.Y,slot.Width,slot.Height);
                    }
                    RitualOverlay.Corners(g,slot,tone,9*scale,(best?3:2)*scale);
                }
                Font face = compact && check ? marker : font;
                var text = g.MeasureString(label, face, Int32.MaxValue, centered);
                float badgeWidth = Math.Min(slot.Width, Math.Max(41*scale,text.Width + 8*scale));
                float badgeHeight = Math.Min(slot.Height * .45f, Math.Max(17, 20 * scale));
                var box = new RectangleF(slot.Left+(slot.Width-badgeWidth)/2,slot.Bottom-badgeHeight,badgeWidth,badgeHeight);
                using (var ink = new SolidBrush(tone))
                using (var edge = new Pen(Color.FromArgb(top || check || r.Stale ? 198 : 71,tone), scale))
                using (var fill = new SolidBrush(best ? Color.FromArgb(5,47,52) : top ?
                    Color.FromArgb(41,31,15) : Color.FromArgb(240,9,14,22)))
                {
                    g.FillRectangle(fill,box);
                    g.DrawRectangle(edge,box.X,box.Y,box.Width,box.Height);
                    // Fit the entire quote, including its currency, instead
                    // of truncating the amount on a reduced-size interface.
                    var state = g.Save();
                    g.TranslateTransform(box.Left + box.Width / 2, box.Top + box.Height / 2);
                    g.ScaleTransform(Math.Min(1, (box.Width - 2) / text.Width), Math.Min(1, box.Height / text.Height));
                    g.DrawString(label, face, ink, PointF.Empty, centered);
                    g.Restore(state);
                }
            }
            g.TranslateTransform(card.X,card.Y);
            g.ScaleTransform(cardScale,cardScale);
            DrawCard(g,value,highlights,kind,width,height,verifyKey,compact && value.Verify > 0);
        }
        return layer;
    }

    private static void DrawLevels(Graphics g, StashGrid stash, ExpeditionResult[] rows, float scale)
    {
        // Copies may reorder rows. Join by cell position so a corrected
        // gem always contributes to the same level bar as before.
        var bars = stash.Cells.Select((cell,i) => new { cell, bar = stash.GemHeaders[i] })
            .ToDictionary(p => p.cell, p => p.bar);
        foreach (var group in rows.GroupBy(r => bars[r.Row.Bounds]))
        {
            var area = group.Key;
            var amount = new StashValue(group.ToArray());
            string count = amount.Priced.Length + (amount.Partial ? " / " + amount.Stacks : "") + " priced";
            string label = amount.Stale > 0 && !amount.Total.HasValue ? "STALE" : amount.Display;
            float right = area.Right - 10 * scale;
            RitualOverlay.Text(g,count,right-284*scale,area.Top,135*scale,area.Height,14*scale,true,Quiet,true);
            RitualOverlay.Text(g,label,right-145*scale,area.Top,145*scale,area.Height,16*scale,true,
                amount.Total.HasValue ? Ice : Amber,true);
        }
    }

    private static void DrawCard(Graphics g, StashValue v, ExpeditionResult[] highlights, string kind, int w, int h, string verifyKey, bool compact)
    {
        bool gems = kind == "Gem";
        Rectangle box = new Rectangle(0,0,w,h);
        using (var shadow = new SolidBrush(Color.FromArgb(140,0,0,0)))
        using (var background = new LinearGradientBrush(box,Color.FromArgb(253,14,32,40),Color.FromArgb(252,11,14,22),90))
        using (var trim = new Pen(Color.FromArgb(187,149,88)))
        using (var line = new Pen(Color.FromArgb(68,195,172,119)))
        {
            g.FillRectangle(shadow,-4,-3,w+8,h+8);
            g.FillRectangle(background,box);
            g.DrawRectangle(trim,box);
            g.DrawRectangle(line,4,4,w-8,h-8);
            RitualOverlay.Corners(g,box,Gold,14,2);
            g.DrawLine(line,18,41,w-18,41);
            g.DrawLine(line,18,122,w-18,122);
            g.DrawLine(line,18,h-44,w-18,h-44);
            g.DrawPolygon(trim, new[]{new Point(26,13),new Point(34,23),new Point(26,33),new Point(18,23)});
            using (var light = new SolidBrush(Ice))
                g.FillPolygon(light, new[]{new Point(26,17),new Point(30,23),new Point(26,29),new Point(22,23)});
        }
        string title = gems ? "GEMS" : kind.ToUpperInvariant();
        if (kind != "Kalguuran Runes") title = "STASH   /   " + title;
        RitualOverlay.Text(g,title,43,8,178,29,14,true,Gold);
        RitualOverlay.Text(g,gems ? "VISIBLE SUBTOTAL" : v.Partial ? "FRESH SUBTOTAL" : "ESTIMATED VALUE",203,9,166,28,12,true,v.Partial?Amber:Quiet,true);
        RitualOverlay.Text(g,v.Display,17,44,239,48,v.Display.Length > 12 ? 23:31,true,v.Total.HasValue?Ice:Amber);
        if (v.Divines.HasValue)
            RitualOverlay.Text(g,v.Divines < .01m ? "<0.01 div" : "≈ " + v.Divines.Value.ToString("#,0.##") + " div",
                252,52,117,36,17,true,Ink,true);
        string unit;
        switch (kind)
        {
            case "Gem": unit = "gems"; break;
            case "Essence": unit = "essences"; break;
            case "Kalguuran Runes": unit = "runes"; break;
            case "Runes": case "Idols": case "Soul Cores": unit = kind.ToLowerInvariant(); break;
            default: unit = "items"; break;
        }
        RitualOverlay.Text(g,v.Quantity.ToString("N0") + " " + unit + " priced",19,86,178,28,14,false,Quiet);
        RitualOverlay.Text(g,gems ? v.Stacks+" gems in view" : v.Priced.Length+" / "+v.Stacks+" stacks",198,86,171,28,14,false,Quiet,true);
        RitualOverlay.Text(g,v.Stacks==0 ? "No stored items detected" : v.Priced.Length==0 ? "No fresh quotes" :
            gems ? "MOST VALUABLE GEM GROUPS" : "MOST VALUABLE STACKS",
            19,128,350,28,12,true,Gold);
        for (int i=0; i<Math.Min(3,highlights.Length); i++)
        {
            var row = highlights[i];
            float y = 156 + 32*i;
            RitualOverlay.Text(g,row.Quantity+"×",18,y,46,28,14,true,Quiet);
            RitualOverlay.Text(g,row.Name,62,y,212,28,row.Name.Length>27?12:14,true,Ink);
            RitualOverlay.Text(g,RitualOverlay.Format(row,false),273,y,96,28,15,true,i==0?Ice:Gold,true);
        }
        string excluded = String.Join("   ·   ",new[] { v.Stale>0 ? v.Stale+" STALE" : null,
            v.Verify>0 ? v.Verify+" to verify" : null, v.Missing>0 ? v.Missing+" unpriced" : null }.Where(s=>s!=null));
        string note = gems ? "Visible groups only" : kind == "Runes" ? "Upgrade slot excluded" :
            SpecialStashCatalog.Supports(kind) ? "Visible storage only" : "Crafting slot excluded";
        RitualOverlay.Text(g,v.Partial ? excluded : note,18,h-39,235,31,12,false,v.Partial?Amber:Quiet);
        RitualOverlay.Text(g,(compact ? "Hover ? + " : "Hover + ") + verifyKey,250,h-39,119,31,12,true,compact ? Lilac : Quiet,true);
    }
}
