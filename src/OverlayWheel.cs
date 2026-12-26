using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

internal sealed class OverlayWheel : InteractiveHud
{
    internal enum WheelState { Closed, LootOnly, ShowTrade, HideTrade }
    // Both layouts share one hub. Only the upper arc changes when a tab links.
    private const int CenterX = 82, CenterY = 106, Radius = 20;
    private const int Inner = 25, Outer = 102;
    private readonly Bitmap logo;
    private WheelState state, options;
    private string tradeSession;
    private float scale;
    internal event Action OpenLootFilter;
    internal event Action ToggleTradeBar;

    internal OverlayWheel(Icon icon) : base("Overlay wheel")
    {
        logo = icon.ToBitmap();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) logo.Dispose();
        base.Dispose(disposing);
    }

    internal static float ScaleFor(Rectangle client)
    {
        return Math.Min(client.Width / (2f * CenterX), Math.Max(.9f, Math.Min(2.5f, client.Height / 1080f)));
    }

    internal static Point Origin(Rectangle client, float scale)
    {
        // The flasks are centered 358px from the left, with the top of their
        // frame 186px above the bottom at the reference HUD height of 1360.
        double hud = client.Height / 1360.0;
        // At small resolutions the buttons stop shrinking. Leave room for
        // the Life, Shield and Ward numbers to the left of the open wheel.
        int x = (int)Math.Round(Math.Max(358 * hud - CenterX * scale, 264 * hud - 6 * scale));
        int y = (int)Math.Round(186 * hud + (CenterY + Radius + 8) * scale);
        return new Point(client.Left + Math.Max(0, Math.Min(x, client.Width - (int)Math.Ceiling(2 * CenterX * scale))),
            client.Bottom - y);
    }

    internal static WheelState OptionsFor(string linkedTab, bool barCollapsed)
    {
        return linkedTab == null ? WheelState.LootOnly : barCollapsed ? WheelState.ShowTrade : WheelState.HideTrade;
    }

    // Build one path for both painting and hit testing, leaving a clear gap between the options.
    private static GraphicsPath Sector(Hit hit, bool single)
    {
        int outer = single ? 88 : Outer;
        int start = single ? -138 : hit == Hit.LootFilter ? -136 : -87;
        int sweep = single ? 96 : 43;
        var path = new GraphicsPath();
        path.AddArc(-outer, -outer, 2 * outer, 2 * outer, start, sweep);
        path.AddArc(-Inner, -Inner, 2 * Inner, 2 * Inner, start + sweep, -sweep);
        path.CloseFigure();
        return path;
    }

    internal static Hit HitTest(Point point, float scale, WheelState state)
    {
        if (scale <= 0) return Hit.None;
        float x = point.X / scale - CenterX, y = point.Y / scale - CenterY;
        if (x * x + y * y <= Radius * Radius) return Hit.Hub;
        if (state == WheelState.Closed) return Hit.None;
        using (var sector = Sector(Hit.LootFilter, state == WheelState.LootOnly))
            if (sector.IsVisible(x, y)) return Hit.LootFilter;
        if (state == WheelState.LootOnly) return Hit.None;
        using (var sector = Sector(Hit.Trade, false))
            return sector.IsVisible(x, y) ? Hit.Trade : Hit.None;
    }

    protected override Hit TargetAt(Point point)
    {
        return HitTest(point, scale, state);
    }

    protected override void SelectTarget(Hit hit)
    {
        state = hit == Hit.Hub && state == WheelState.Closed ? options : WheelState.Closed;
        if (hit != Hit.Hub) ResetPointer();
        UpdatePointer();
        if (hit == Hit.LootFilter && OpenLootFilter != null) OpenLootFilter();
        if (hit == Hit.Trade && ToggleTradeBar != null) ToggleTradeBar();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        if (!Visible) state = WheelState.Closed;
        base.OnVisibleChanged(e);
    }

    internal void Present(IntPtr window, Rectangle client, string linkedTab, bool barCollapsed)
    {
        Attach(window, client);
        // Check the whole wheel on the normal game refresh. The transparent
        // gap between the hub and the option also fires MouseLeave.
        bool movedAway = state != WheelState.Closed && pressed == Hit.None &&
            !Rectangle.Inflate(Bounds, 8, 8).Contains(Cursor.Position);
        WheelState next = OptionsFor(linkedTab, barCollapsed);
        if (Visible && !movedAway && tradeSession == linkedTab && options == next) return;
        // Never carry a press across a menu change or a replacement tab.
        state = WheelState.Closed;
        ResetPointer();
        tradeSession = linkedTab;
        options = next;
        scale = ScaleFor(client);
        Repaint();
    }

    protected override void Repaint()
    {
        using (var image = Render(logo, scale, state, hover, pressed))
            PaintLayer(image, Origin(ClientArea, scale), 255);
        if (!Visible) Show();
    }

    internal static Bitmap Render(Bitmap logo, float scale, WheelState state,
        Hit hover = Hit.None, Hit pressed = Hit.None)
    {
        var image = new Bitmap((int)Math.Ceiling(2 * CenterX * scale),
            (int)Math.Ceiling((CenterY + Radius + 4) * scale), PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(image))
        {
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(CenterX, CenterY);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            bool open = state != WheelState.Closed;
            if (open)
            {
                DrawOption(g, Hit.LootFilter, state, hover, pressed);
                if (state != WheelState.LootOnly) DrawOption(g, Hit.Trade, state, hover, pressed);
            }

            bool over = hover == Hit.Hub;
            var circle = new Rectangle(-Radius, -Radius, 2 * Radius, 2 * Radius);
            Color top = over ? Color.FromArgb(98, 70, 128) : Color.FromArgb(52, 42, 67);
            Color gold = over ? Color.FromArgb(255, 229, 161) : Color.FromArgb(213, 168, 98);
            using (var fill = new LinearGradientBrush(circle, top, Color.FromArgb(16, 14, 25), 90f))
            using (var rim = new Pen(gold, 1.5f))
            using (var inset = new Pen(Color.FromArgb(96, 214, 186, 153)))
            {
                g.FillEllipse(fill, circle);
                g.DrawEllipse(rim, circle);
                g.DrawEllipse(inset, -17, -17, 34, 34);
                if (open)
                {
                    rim.Width = 2;
                    rim.StartCap = rim.EndCap = LineCap.Round;
                    g.DrawLine(rim, -6, -6, 6, 6);
                    g.DrawLine(rim, -6, 6, 6, -6);
                }
                else
                {
                    int r = pressed == Hit.Hub ? 12 : 14;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(logo, -r, -r, 2 * r, 2 * r);
                }
            }
        }
        return image;
    }

    private static void DrawOption(Graphics g, Hit hit, WheelState state, Hit hover, Hit pressed)
    {
        bool single = state == WheelState.LootOnly, loot = hit == Hit.LootFilter, over = hover == hit;
        Color top = over && pressed != hit ? Color.FromArgb(98, 70, 135) : Color.FromArgb(51, 40, 69);
        Color gold = over ? Color.FromArgb(255, 229, 161) : Color.FromArgb(213, 168, 98);
        using (var path = Sector(hit, single))
        using (var fill = new LinearGradientBrush(new Point(0, -Outer), Point.Empty, top, Color.FromArgb(20, 16, 30)))
        using (var rim = new Pen(gold, 1.4f) { LineJoin = LineJoin.Round })
        using (var font = new Font("Segoe UI", single ? 14 : 13, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.FillPath(fill, path);
            g.DrawPath(rim, path);
            int x = single ? 0 : loot ? -27 : 27;
            if (loot)
            {
                int y = single ? -68 : -84;
                rim.Width = 1.8f;
                g.DrawPolygon(rim, new[] { new Point(x - 9, y - 7), new Point(x + 9, y - 7),
                    new Point(x + 2, y + 1), new Point(x + 2, y + 6),
                    new Point(x - 2, y + 8), new Point(x - 2, y + 1) });
            }
            else DrawEye(g, x, -84, gold, state == WheelState.HideTrade);
            string label = single ? "Loot filter" : loot ? "Loot\nfilter" :
                state == WheelState.ShowTrade ? "Show\nTrade" : "Hide\nTrade";
            g.DrawString(label, font, Brushes.White, new PointF(x, single ? -48 : -59), format);
        }
    }
}
