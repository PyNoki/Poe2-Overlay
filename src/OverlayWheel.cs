using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

internal sealed class OverlayWheel : InteractiveHud
{
    // Keep the hub fixed as the upper sector opens. All unused pixels are transparent.
    private const int CenterX = 82, CenterY = 96, Radius = 20;
    private const int Inner = 25, Outer = 88, Sweep = 96;
    private readonly Bitmap logo;
    private bool open, collapsed;
    private float scale;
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
        return Math.Max(.9f, Math.Min(2.5f, client.Height / 1080f));
    }

    internal static Point Origin(Rectangle client, float scale)
    {
        // The flasks are centered 358px from the left, with the top of their
        // frame 186px above the bottom at the reference HUD height of 1360.
        double hud = client.Height / 1360.0;
        // At small resolutions the buttons stop shrinking. Leave room for
        // the Life, Shield and Ward numbers to the left of the open wheel.
        int x = (int)Math.Round(Math.Max(358 * hud - CenterX * scale, 264 * hud - 8 * scale));
        int y = (int)Math.Round(186 * hud + (CenterY + Radius + 8) * scale);
        return new Point(client.Left + Math.Max(0, Math.Min(x, client.Width - (int)Math.Ceiling(2 * CenterX * scale))),
            client.Bottom - y);
    }

    private static GraphicsPath TradeSector()
    {
        var path = new GraphicsPath();
        path.AddArc(-Outer, -Outer, 2 * Outer, 2 * Outer, -90 - Sweep / 2, Sweep);
        path.AddArc(-Inner, -Inner, 2 * Inner, 2 * Inner, -90 + Sweep / 2, -Sweep);
        path.CloseFigure();
        return path;
    }

    internal static Hit HitTest(Point point, float scale, bool open)
    {
        if (scale <= 0) return Hit.None;
        float x = point.X / scale - CenterX, y = point.Y / scale - CenterY;
        if (x * x + y * y <= Radius * Radius) return Hit.Hub;
        if (!open) return Hit.None;
        using (var sector = TradeSector())
            return sector.IsVisible(x, y) ? Hit.Trade : Hit.None;
    }

    protected override Hit TargetAt(Point point)
    {
        return HitTest(point, scale, open);
    }

    protected override void SelectTarget(Hit hit)
    {
        open = hit == Hit.Hub && !open;
        if (hit == Hit.Trade) ResetPointer();
        UpdatePointer();
        if (hit == Hit.Trade && ToggleTradeBar != null) ToggleTradeBar();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        if (!Visible) open = false;
        base.OnVisibleChanged(e);
    }

    internal void Present(IntPtr window, Rectangle client, bool barCollapsed)
    {
        Attach(window, client);
        // Check the whole wheel on the normal game refresh. The transparent
        // gap between the hub and the option also fires MouseLeave.
        bool movedAway = open && pressed == Hit.None && !Rectangle.Inflate(Bounds, 8, 8).Contains(Cursor.Position);
        if (Visible && !movedAway && collapsed == barCollapsed) return;
        open = false;
        ResetPointer();
        collapsed = barCollapsed;
        scale = ScaleFor(client);
        Repaint();
    }

    protected override void Repaint()
    {
        using (var image = Render(logo, scale, open, collapsed, hover, pressed))
            PaintLayer(image, Origin(ClientArea, scale), 255);
        if (!Visible) Show();
    }

    internal static Bitmap Render(Bitmap logo, float scale, bool open, bool collapsed,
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
            if (open) DrawTrade(g, collapsed, hover == Hit.Trade, pressed == Hit.Trade);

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

    private static void DrawTrade(Graphics g, bool collapsed, bool over, bool down)
    {
        Color top = over && !down ? Color.FromArgb(98, 70, 135) : Color.FromArgb(51, 40, 69);
        Color gold = over ? Color.FromArgb(255, 229, 161) : Color.FromArgb(213, 168, 98);
        using (var path = TradeSector())
        using (var fill = new LinearGradientBrush(new Point(0, -Outer), Point.Empty, top, Color.FromArgb(20, 16, 30)))
        using (var rim = new Pen(gold, 1.4f) { LineJoin = LineJoin.Round })
        using (var font = new Font("Segoe UI", 14, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.FillPath(fill, path);
            g.DrawPath(rim, path);
            DrawEye(g, 0, -68, gold, !collapsed);
            g.DrawString(collapsed ? "Show Trade" : "Hide Trade", font, Brushes.White, new PointF(0, -48), format);
        }
    }
}
