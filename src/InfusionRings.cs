using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

public sealed class InfusionSettings
{
    public bool Enabled { get; set; }
    public bool Split { get; set; }
    public bool HideEmpty { get; set; }
    public int IceMax { get; set; }
    public int LightningMax { get; set; }
    public int FireMax { get; set; }
    public int Scale { get; set; }
    public int Transparency { get; set; }
    public int Horizontal { get; set; }
    public int Vertical { get; set; }

    internal byte OpacityAlpha
    {
        get { return (byte)(((100 - Transparency) * 255 + 50) / 100); }
    }

    public InfusionSettings()
    {
        Enabled = true;
        IceMax = 4;
        LightningMax = 3;
        FireMax = 3;
        Scale = 100;
    }

    public void Normalize()
    {
        IceMax = Math.Max(1, Math.Min(9, IceMax));
        LightningMax = Math.Max(1, Math.Min(9, LightningMax));
        FireMax = Math.Max(1, Math.Min(9, FireMax));
        Scale = Math.Max(65, Math.Min(150, Scale));
        Transparency = Math.Max(0, Math.Min(100, Transparency));
        Horizontal = Math.Max(-45, Math.Min(240, Horizontal));
        Vertical = Math.Max(-240, Math.Min(240, Vertical));
    }
}

// All coordinates are relative to the character's torso, at a 1360px client height.
// The preview and the layered window share both geometry and painting.
internal static class InfusionRings
{
    internal static readonly Color Ice = Color.FromArgb(90, 223, 255);
    internal static readonly Color Lightning = Color.FromArgb(200, 152, 255);
    internal static readonly Color Fire = Color.FromArgb(255, 166, 61);
    private enum Element { Ice, Lightning, Fire }
    private enum Band { Outer, Middle, Inner }

    internal static float Unit(Size client)
    {
        return Math.Min(client.Height / 1360f, client.Width / 1160f);
    }

    internal static Rectangle Bounds(Size client, InfusionSettings settings)
    {
        float unit = Unit(client);
        float scale = unit * settings.Scale / 100f;
        int right = (int)Math.Ceiling(220 * scale + settings.Horizontal * unit);
        int left = settings.Split ? -right : (int)Math.Floor(49 * scale + settings.Horizontal * unit);
        int y = (int)Math.Round(settings.Vertical * unit);
        int height = (int)Math.Ceiling(165 * scale);
        return Rectangle.FromLTRB(left, y - height, right, y + height);
    }

    internal static Bitmap Render(Size client, InfusionSettings settings, InfusionStacks stacks)
    {
        Rectangle rect = Bounds(client, settings);
        var result = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(result))
            Draw(g, new PointF(-rect.X, -rect.Y), Unit(client), settings, stacks);
        return result;
    }

    internal static void Draw(Graphics g, PointF centre, float unit, InfusionSettings settings, InfusionStacks stacks)
    {
        GraphicsState state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TranslateTransform(centre.X, centre.Y + settings.Vertical * unit);
        float scale = settings.Scale * unit / 100f;
        g.ScaleTransform(scale, scale);
        float spacing = settings.Horizontal * unit / scale;
        DrawRing(g, Element.Ice, stacks.Ice, settings.IceMax, settings.Split, Band.Outer, spacing, settings.HideEmpty);
        DrawRing(g, Element.Lightning, stacks.Lightning, settings.LightningMax, false,
            settings.Split ? Band.Outer : Band.Middle, spacing, settings.HideEmpty);
        DrawRing(g, Element.Fire, stacks.Fire, settings.FireMax, false,
            settings.Split ? Band.Middle : Band.Inner, spacing, settings.HideEmpty);
        g.Restore(state);
    }

    private static PointF Polar(float radius, float angle)
    {
        double a = angle * Math.PI / 180;
        return new PointF((float)Math.Cos(a) * radius, (float)Math.Sin(a) * radius);
    }

    private static RectangleF Circle(float radius)
    {
        return new RectangleF(-radius, -radius, 2 * radius, 2 * radius);
    }

    private static void DrawRing(Graphics g, Element element, int count, int cap, bool left, Band band,
        float spacing, bool hideEmpty)
    {
        if (count < 0 || (count == 0 && hideEmpty))
            return;

        float radius = band == Band.Outer ? 185 : band == Band.Middle ? 154 : 123;
        float halfWidth = band == Band.Outer ? 8f : 6.6f;
        float angle = band == Band.Outer ? 37 : band == Band.Middle ? 26 : 15;
        int slots = Math.Max(count, cap);
        float step = 2 * angle / slots;
        Color bright, edge, shadow;
        switch (element)
        {
            case Element.Ice:
                bright = Ice;
                edge = Color.FromArgb(0, 125, 232);
                shadow = Color.FromArgb(8, 40, 67);
                break;
            case Element.Lightning:
                bright = Lightning;
                edge = Color.FromArgb(106, 46, 226);
                shadow = Color.FromArgb(40, 19, 72);
                break;
            default:
                bright = Fire;
                edge = Color.FromArgb(244, 65, 9);
                shadow = Color.FromArgb(83, 27, 8);
                break;
        }
        GraphicsState state = g.Save();
        if (left)
            g.ScaleTransform(-1, 1);
        g.TranslateTransform(spacing, 0);

        // Only the filled portion casts light. Dark rails keep the outline readable on bright ground.
        if (count > 0)
        {
            for (int i = 1; i <= 6; i++)
            {
                using (var halo = new Pen(Color.FromArgb(29 - 4 * i, edge), 2 * halfWidth + 6 * i)
                    { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(halo, Circle(radius), angle - count * step, count * step);
            }
        }
        using (var outline = new Pen(Color.FromArgb(216, 3, 5, 13), halfWidth * 2 + 6))
            g.DrawArc(outline, Circle(radius), -angle - .6f, angle * 2 + 1.2f);
        using (var rail = new Pen(Color.FromArgb(count > 0 ? 165 : 86, bright), 1))
        {
            g.DrawArc(rail, Circle(radius - halfWidth - 1), -angle, 2 * angle);
            g.DrawArc(rail, Circle(radius + halfWidth + 1), -angle, 2 * angle);
        }

        for (int i = 0; i < slots; i++)
        {
            float mid = angle - (i + .5f) * step;
            var cell = g.Save();
            g.RotateTransform(mid);
            DrawSegment(g, radius, halfWidth, step - 1.05f, i < count, bright, edge, shadow);
            g.Restore(cell);
        }

        var tip = g.Save();
        g.RotateTransform(-angle);
        Diamond(g, radius, -8, 5f, 7.5f, count >= cap ? bright : shadow);
        g.Restore(tip);
        g.Restore(state);

        float x = (band == Band.Outer ? 125 : band == Band.Middle ? 107 : 89) + spacing;
        float y = band == Band.Outer ? 132 : band == Band.Middle ? 88 : 47;
        DrawBadge(g, left ? -x : x, y, count, element, bright, edge);
    }

    private static void DrawSegment(Graphics g, float r, float w, float sweep, bool lit,
        Color bright, Color edge, Color shadow)
    {
        float half = sweep / 2;
        using (var path = new GraphicsPath())
        {
            path.AddArc(Circle(r + w), -half, sweep);
            path.AddArc(Circle(r - w), half, -sweep);
            path.CloseFigure();
            var band = new RectangleF(r - w - 2, -r, 2 * w + 4, 2 * r);
            using (var glass = new LinearGradientBrush(band, shadow, edge, LinearGradientMode.Horizontal))
            {
                if (lit)
                    glass.InterpolationColors = new ColorBlend
                    {
                        Colors = new[] { edge, bright, Color.White, bright, edge, shadow },
                        Positions = new[] { 0f, .25f, .36f, .5f, .82f, 1f }
                    };
                else
                    glass.InterpolationColors = new ColorBlend
                    {
                        Colors = new[] { Color.FromArgb(11, 16, 29), shadow, Color.FromArgb(12, 13, 26) },
                        Positions = new[] { 0f, .45f, 1f }
                    };
                g.FillPath(glass, path);
            }
            using (var bevel = new Pen(Color.FromArgb(lit ? 235 : 126, bright), 1.1f))
                g.DrawPath(bevel, path);
        }

        if (lit)
        {
            // Small cut faces at each end, with one white spark per charge.
            using (var glint = new SolidBrush(Color.FromArgb(118, Color.White)))
            using (var facet = new SolidBrush(Color.FromArgb(125, shadow)))
            {
                g.FillPolygon(glint, new[] { Polar(r - w, -half), Polar(r + w, -half), Polar(r - .35f * w, -half + 2) });
                g.FillPolygon(facet, new[] { Polar(r - w, half), Polar(r + w, half), Polar(r + .5f * w, half - 2) });
            }
            float spark = Math.Min(7, r * half * .012f);
            using (var white = new SolidBrush(Color.White))
                g.FillPolygon(white, new[] { new PointF(r, -spark), new PointF(r + 1, -1), new PointF(r + 4, 0),
                    new PointF(r + 1, 1), new PointF(r, spark), new PointF(r - 1, 1), new PointF(r - 4, 0), new PointF(r - 1, -1) });
        }
    }

    private static void Diamond(Graphics g, float x, float y, float w, float h, Color fill)
    {
        PointF[] points = { new PointF(x, y - h), new PointF(x + w, y), new PointF(x, y + h), new PointF(x - w, y) };
        using (var body = new SolidBrush(fill))
        using (var outline = new Pen(Color.FromArgb(232, 3, 6, 12), 4))
        using (var rim = new Pen(Color.FromArgb(211, 221, 237), 1.1f))
        {
            g.DrawPolygon(outline, points);
            g.FillPolygon(body, points);
            using (var face = new SolidBrush(Color.FromArgb(128, 3, 7, 24)))
                g.FillPolygon(face, new[] { points[0], points[1], points[2] });
            g.DrawPolygon(rim, points);
        }
    }

    private static void DrawBadge(Graphics g, float x, float y, int count, Element element, Color bright, Color edge)
    {
        GraphicsState state = g.Save();
        g.TranslateTransform(x, y);
        PointF[] frame = { new PointF(-31, 0), new PointF(-23, -16), new PointF(22, -16),
            new PointF(30, 0), new PointF(22, 16), new PointF(-23, 16) };
        using (var backing = new LinearGradientBrush(new RectangleF(-31, -17, 62, 34),
            Color.FromArgb(246, 27, 38, 56), Color.FromArgb(245, 2, 5, 13), LinearGradientMode.Vertical))
        using (var outline = new Pen(Color.FromArgb(235, 3, 6, 12), 4))
        using (var rim = new Pen(Color.FromArgb(count > 0 ? 225 : 100, bright), 1.25f))
        {
            g.DrawPolygon(outline, frame);
            g.FillPolygon(backing, frame);
            g.DrawPolygon(rim, frame);
        }

        using (var glyph = new GraphicsPath())
        using (var digits = new FontFamily("Segoe UI"))
        using (var format = StringFormat.GenericTypographic)
        using (var ink = new SolidBrush(count > 0 ? Color.White : Color.FromArgb(162, 180, 202)))
        {
            glyph.AddString(count.ToString(), digits, (int)FontStyle.Bold, 27, PointF.Empty, format);
            RectangleF box = glyph.GetBounds();
            g.TranslateTransform(11 - box.X - box.Width / 2, -box.Y - box.Height / 2);
            g.FillPath(ink, glyph);
        }
        g.Restore(state);
        state = g.Save();
        g.TranslateTransform(x - 11, y);
        DrawSymbol(g, element, count == 0 ? Color.FromArgb(74, bright) : bright,
            count == 0 ? Color.Transparent : edge);
        g.Restore(state);
    }

    private static void DrawSymbol(Graphics g, Element element, Color light, Color edge)
    {
        using (var icon = new GraphicsPath())
        {
            if (element == Element.Ice)
            {
                for (int i = 0; i < 6; i++)
                {
                    float a = i * 60 + 30;
                    icon.StartFigure();
                    icon.AddLine(PointF.Empty, Polar(10.5f, a));
                    icon.StartFigure();
                    icon.AddLines(new[] { Polar(9, a - 21), Polar(5.6f, a), Polar(9, a + 21) });
                }
            }
            else if (element == Element.Fire)
            {
                icon.AddBezier(-1, -12, 0, -6, -6, -5, -5, 1);
                icon.AddBezier(-5, 1, -7, 0, -7, -2, -7, -3);
                icon.AddBezier(-7, -3, -13, 6, -5, 11, 0, 11);
                icon.AddBezier(0, 11, 7, 11, 12, 4, 6, -5);
                icon.AddLine(6, -5, 4, -1);
                icon.AddBezier(4, -1, 5, -6, 2, -10, -1, -12);
                icon.CloseFigure();
            }
            else
            {
                icon.AddPolygon(new[] { new PointF(1, -11), new PointF(8, -11), new PointF(1, -1.5f),
                    new PointF(7, -1.5f), new PointF(-6, 12), new PointF(-2, 1.5f), new PointF(-8, 1.5f) });
            }
            using (var halo = new Pen(Color.FromArgb(edge.A / 3, edge), 4) { LineJoin = LineJoin.Round })
                g.DrawPath(halo, icon);
            if (element == Element.Ice)
            {
                using (var pen = new Pen(light, 1.7f))
                    g.DrawPath(pen, icon);
            }
            else
            {
                using (var brush = new SolidBrush(light))
                    g.FillPath(brush, icon);
                if (element == Element.Fire)
                {
                    using (var core = new GraphicsPath())
                    using (var glow = new SolidBrush(Color.FromArgb(light.A, 255, 246, 178)))
                    {
                        core.AddBezier(1, -2, 1, 3, -7, 6, -1, 10);
                        core.AddBezier(-1, 10, 3, 11, 6, 6, 1, -2);
                        g.FillPath(glow, core);
                    }
                }
            }
        }
    }
}
