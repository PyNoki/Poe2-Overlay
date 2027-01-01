using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

internal sealed class OverlayWheel : InteractiveHud
{
    internal enum WheelState { Closed, LootOnly, ShowTrade, HideTrade }
    // Keep the two loot actions in the same place as tabs link and unlink.
    // Extend to the right for Trade, away from the Life, Shield and Ward text.
    private const int CenterX = 82, CenterY = 106, Radius = 20;
    private const int Inner = 25, Outer = 102;
    private const int WidthUnits = CenterX + Outer + 4;
    private const int HubExtent = Radius + 4;
    private readonly Bitmap logo;
    private readonly LeaveDelay leave = new LeaveDelay();
    private WheelState state, options;
    private string tradeSession;
    private float scale;
    internal event Action OpenLootFilter;
    internal event Action PickLoot;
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
        return Math.Min(client.Width / (float)WidthUnits, Math.Max(.9f, Math.Min(2.5f, client.Height / 1080f)));
    }

    // The idle layer only covers the hub and its anti-aliased rim. Translate
    // painting and hit testing by the same whole pixels so the hub stays put
    // when the menu opens, even at fractional display scales.
    private static Point LayerOffset(float scale, WheelState state)
    {
        return state == WheelState.Closed ?
            new Point((int)((CenterX - HubExtent) * scale), (int)((CenterY - HubExtent) * scale)) :
            Point.Empty;
    }

    internal static Point Origin(Rectangle client, float scale, WheelState state)
    {
        // The flasks are centered 358px from the left, with the top of their
        // frame 186px above the bottom at the reference HUD height of 1360.
        double hud = client.Height / 1360.0;
        // At small resolutions the buttons stop shrinking. Leave room for
        // the Life, Shield and Ward numbers to the left of the open wheel.
        int x = (int)Math.Round(Math.Max(358 * hud - CenterX * scale, 264 * hud - 6 * scale));
        int y = (int)Math.Round(186 * hud + (CenterY + Radius + 8) * scale);
        var offset = LayerOffset(scale, state);
        return new Point(client.Left + Math.Max(0, Math.Min(x, client.Width - (int)Math.Ceiling(WidthUnits * scale))) + offset.X,
            client.Bottom - y + offset.Y);
    }

    internal static WheelState OptionsFor(string linkedTab, bool barCollapsed)
    {
        return linkedTab == null ? WheelState.LootOnly : barCollapsed ? WheelState.ShowTrade : WheelState.HideTrade;
    }

    // Only used while the wheel is open. This area controls dismissal,
    // never hit testing. Empty pixels still pass clicks through to the game.
    internal sealed class LeaveDelay
    {
        private Rectangle area;
        private int? outsideSince;

        internal void SetLayer(Point origin, Size size, float scale)
        {
            int margin = (int)Math.Ceiling(24 * scale);
            area = Rectangle.Inflate(new Rectangle(origin, size), margin, margin);
        }

        internal void Reset() { outsideSince = null; }

        internal bool ShouldClose(Point cursor, bool pressed, int now)
        {
            if (pressed || area.Contains(cursor))
            {
                Reset();
                return false;
            }
            if (!outsideSince.HasValue) outsideSince = now;
            return unchecked((uint)(now - outsideSince.Value)) >= 600;
        }
    }

    // Build one path for both painting and hit testing, leaving a clear gap between the options.
    private static GraphicsPath Sector(Hit hit)
    {
        int start = hit == Hit.LootFilter ? -136 : hit == Hit.PickLoot ? -87 : -38;
        const int sweep = 43;
        var path = new GraphicsPath();
        path.AddArc(-Outer, -Outer, 2 * Outer, 2 * Outer, start, sweep);
        path.AddArc(-Inner, -Inner, 2 * Inner, 2 * Inner, start + sweep, -sweep);
        path.CloseFigure();
        return path;
    }

    internal static Hit HitTest(Point point, float scale, WheelState state)
    {
        if (scale <= 0) return Hit.None;
        point.Offset(LayerOffset(scale, state));
        float x = point.X / scale - CenterX, y = point.Y / scale - CenterY;
        if (x * x + y * y <= Radius * Radius) return Hit.Hub;
        if (state == WheelState.Closed) return Hit.None;
        using (var sector = Sector(Hit.LootFilter))
            if (sector.IsVisible(x, y)) return Hit.LootFilter;
        using (var sector = Sector(Hit.PickLoot))
            if (sector.IsVisible(x, y)) return Hit.PickLoot;
        if (state == WheelState.LootOnly) return Hit.None;
        using (var sector = Sector(Hit.Trade))
            return sector.IsVisible(x, y) ? Hit.Trade : Hit.None;
    }

    protected override Hit TargetAt(Point point)
    {
        return HitTest(point, scale, state);
    }

    protected override void SelectTarget(Hit hit)
    {
        leave.Reset();
        state = hit == Hit.Hub && state == WheelState.Closed ? options : WheelState.Closed;
        if (hit != Hit.Hub) ResetPointer();
        UpdatePointer();
        if (hit == Hit.LootFilter && OpenLootFilter != null) OpenLootFilter();
        if (hit == Hit.PickLoot && PickLoot != null) PickLoot();
        if (hit == Hit.Trade && ToggleTradeBar != null) ToggleTradeBar();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        // A brief return to a button can happen between foreground ticks.
        if (state != WheelState.Closed) leave.Reset();
        base.OnMouseMove(e);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        if (!Visible)
        {
            state = WheelState.Closed;
            leave.Reset();
        }
        base.OnVisibleChanged(e);
    }

    internal void Present(IntPtr window, Rectangle client, string linkedTab, bool barCollapsed)
    {
        Attach(window, client);
        bool movedAway = state != WheelState.Closed &&
            leave.ShouldClose(Cursor.Position, pressed != Hit.None, Environment.TickCount);
        WheelState next = OptionsFor(linkedTab, barCollapsed);
        if (Visible && !movedAway && tradeSession == linkedTab && options == next) return;
        // Updating Trade must not dismiss the loot options. Discard any
        // pending press so it cannot act on a replacement tab.
        state = movedAway || !Visible || state == WheelState.Closed ? WheelState.Closed : next;
        if (state == WheelState.Closed) leave.Reset();
        ResetPointer();
        tradeSession = linkedTab;
        options = next;
        scale = ScaleFor(client);
        Repaint();
    }

    protected override void Repaint()
    {
        using (var image = Render(logo, scale, state, hover, pressed))
        {
            var origin = Origin(ClientArea, scale, state);
            PaintLayer(image, origin, 255);
            // Use the exact screen pixels sent to UpdateLayeredWindow.
            // The closed hub and expanded wheel have different origins.
            if (state != WheelState.Closed) leave.SetLayer(origin, image.Size, scale);
        }
        if (!Visible) Show();
    }

    internal static Bitmap Render(Bitmap logo, float scale, WheelState state,
        Hit hover = Hit.None, Hit pressed = Hit.None)
    {
        bool open = state != WheelState.Closed;
        var offset = LayerOffset(scale, state);
        var image = new Bitmap((int)Math.Ceiling((open ? WidthUnits : 2 * HubExtent) * scale),
            (int)Math.Ceiling((open ? CenterY + HubExtent : 2 * HubExtent) * scale), PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(image))
        {
            g.TranslateTransform(-offset.X, -offset.Y);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(CenterX, CenterY);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            if (open)
            {
                DrawOption(g, Hit.LootFilter, state, hover, pressed);
                DrawOption(g, Hit.PickLoot, state, hover, pressed);
                if (state != WheelState.LootOnly) DrawOption(g, Hit.Trade, state, hover, pressed);
            }

            bool over = hover == Hit.Hub;
            var circle = new Rectangle(-Radius, -Radius, 2 * Radius, 2 * Radius);
            Color top = over ? Color.FromArgb(95, 66, 138) : Color.FromArgb(56, 39, 77);
            Color ink = over ? Color.White : LootTheme.Accent;
            using (var fill = new LinearGradientBrush(circle, top, LootTheme.Bg, 90f))
            using (var rim = new Pen(ink, 1.4f))
            using (var inset = new Pen(Color.FromArgb(75, LootTheme.Accent)))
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
        bool trade = hit == Hit.Trade, over = hover == hit;
        bool highlighted = over && pressed != hit;
        Color top = highlighted ? Color.FromArgb(231, 215, 255) : LootTheme.Selected;
        Color bottom = highlighted ? LootTheme.Accent : LootTheme.Bg;
        Color glyph = highlighted ? LootTheme.Raised : LootTheme.Accent;
        using (var path = Sector(hit))
        using (var fill = new LinearGradientBrush(path.GetBounds(), top, bottom, 90f))
        using (var rim = new Pen(over ? LootTheme.Text : Color.FromArgb(140, 112, 185), 1.15f) { LineJoin = LineJoin.Round })
        using (var font = new Font("Segoe UI Semibold", 13, GraphicsUnit.Pixel))
        using (var text = new SolidBrush(highlighted ? LootTheme.Bg : LootTheme.Text))
        using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.FillPath(fill, path);
            g.DrawPath(rim, path);
            rim.Color = glyph;
            rim.Width = 1.8f;
            rim.StartCap = rim.EndCap = LineCap.Round;
            int x = trade ? 74 : hit == Hit.LootFilter ? -27 : 27;
            int y = trade ? -39 : -84;
            if (hit == Hit.LootFilter)
            {
                g.DrawPolygon(rim, new[] { new Point(x - 9, y - 7), new Point(x + 9, y - 7),
                    new Point(x + 2, y + 1), new Point(x + 2, y + 6),
                    new Point(x - 2, y + 8), new Point(x - 2, y + 1) });
            }
            else if (hit == Hit.PickLoot)
            {
                g.DrawEllipse(rim, x - 7, y - 7, 14, 14);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    g.DrawLine(rim, x + 4 * sign, y, x + 10 * sign, y);
                    g.DrawLine(rim, x, y + 4 * sign, x, y + 10 * sign);
                }
            }
            else DrawEye(g, x, y, glyph, state == WheelState.HideTrade);
            string label = hit == Hit.LootFilter ? "Loot\nfilter" : hit == Hit.PickLoot ? "Pick\nloot" :
                state == WheelState.ShowTrade ? "Show\nTrade" : "Hide\nTrade";
            g.DrawString(label, font, text, new PointF(x, y + 25), format);
        }
    }
}
