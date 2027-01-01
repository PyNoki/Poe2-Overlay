using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;

public sealed class InfusionSettings
{
    public bool Enabled { get; set; }
    public bool TrackIce { get; set; }
    public bool TrackLightning { get; set; }
    public bool TrackFire { get; set; }
    public bool TrackFrenzy { get; set; }
    public bool TrackSand { get; set; }
    public bool Split { get; set; }
    public bool HideEmpty { get; set; }
    public int IceMax { get; set; }
    public int LightningMax { get; set; }
    public int FireMax { get; set; }
    public int FrenzyMax { get; set; }
    public bool TrackRage { get; set; }
    public int RageMax { get; set; }
    public bool TrackGlory { get; set; }
    public int GlorySlot { get; set; }
    public string GloryReference { get; set; }
    public bool TrackShroud { get; set; }
    public int ShroudSlot { get; set; }
    public bool TrackEclipse { get; set; }
    public int EclipseSlot { get; set; }
    // Keep the v1.31.0 XML key so upgrading preserves the user's selection.
    [System.Xml.Serialization.XmlElement("TrackVerisium")]
    public bool TrackRainOfBlades { get; set; }
    // Optional #RRGGBB overrides. Leave unset to use the original badge colors.
    public string RainColor { get; set; }
    public string ShroudColor { get; set; }
    public string EclipseColor { get; set; }
    public string TearColor { get; set; }
    public string RageColor { get; set; }
    public string GloryColor { get; set; }
    public bool TrackTear { get; set; }
    public int TearSlot { get; set; }
    public int Scale { get; set; }
    public int Transparency { get; set; }
    public int Horizontal { get; set; }
    public int Vertical { get; set; }

    internal byte OpacityAlpha
    {
        get { return (byte)(((100 - Transparency) * 255 + 50) / 100); }
    }

    internal bool ReadBuffRow
    {
        get { return TrackIce || TrackLightning || TrackFire || TrackFrenzy || TrackSand || TrackRainOfBlades; }
    }

    internal bool ReadGlory
    {
        get { return TrackGlory && !String.IsNullOrWhiteSpace(GloryReference); }
    }

    internal bool CanTrack
    {
        get { return Enabled && OpacityAlpha > 0 && (ReadBuffRow || TrackRage || ReadGlory || TrackShroud || TrackTear || TrackEclipse); }
    }

    public InfusionSettings()
    {
        // Only a saved or explicitly checked master switch starts live reads.
        // Existing profiles tracked all three elements before these checkboxes.
        TrackIce = TrackLightning = TrackFire = true;
        TrackFrenzy = true;
        TrackSand = true;
        IceMax = 4;
        LightningMax = 3;
        FireMax = 3;
        FrenzyMax = 3;
        RageMax = 30;
        GloryReference = "";
        ShroudSlot = SkillBar.UpperRight;
        EclipseSlot = SkillBar.BottomFourth;
        TearSlot = SkillBar.UpperMiddle;
        Scale = 100;
    }

    internal InfusionSettings Copy() { return (InfusionSettings)MemberwiseClone(); }

    public void Normalize()
    {
        IceMax = Math.Max(1, Math.Min(9, IceMax));
        LightningMax = Math.Max(1, Math.Min(9, LightningMax));
        FireMax = Math.Max(1, Math.Min(9, FireMax));
        FrenzyMax = Math.Max(1, Math.Min(9, FrenzyMax));
        RageMax = Math.Max(1, Math.Min(200, RageMax));
        if (ShroudSlot < 0 || ShroudSlot > SkillBar.UpperRight)
            ShroudSlot = SkillBar.UpperRight;
        if (EclipseSlot < 0 || EclipseSlot > SkillBar.UpperRight)
            EclipseSlot = SkillBar.BottomFourth;
        if (TearSlot < 0 || TearSlot > SkillBar.UpperRight)
            TearSlot = SkillBar.UpperMiddle;
        if (GlorySlot < 0 || GlorySlot > SkillBar.UpperRight)
        {
            GlorySlot = 0;
            GloryReference = "";
        }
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
    internal static readonly Color Frenzy = Color.FromArgb(91, 255, 142);
    internal static readonly Color Sand = Color.FromArgb(255, 216, 120);
    internal static readonly Color Rage = Color.FromArgb(255, 112, 93);
    internal static readonly Color Glory = Color.FromArgb(255, 212, 100);
    internal static readonly Color Shroud = Color.FromArgb(88, 244, 209);
    internal static readonly Color Tear = Color.FromArgb(209, 113, 255);
    internal static readonly Color Eclipse = Color.FromArgb(155, 236, 255);
    internal static readonly Color Rain = Color.FromArgb(101, 164, 255);
    private const int FirstResource = 75, ResourceStep = 37;
    private const int TimerExtra = 10;
    private const int SandWarningSeconds = 5;
    private enum Element { Ice, Lightning, Fire, Frenzy }

    internal static Color BadgeColor(string hex, Color fallback)
    {
        int rgb;
        if (hex == null || hex.Length != 7 || hex[0] != '#' ||
            !int.TryParse(hex.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb))
            return fallback;
        return Color.FromArgb(255, Color.FromArgb(rgb));
    }

    private sealed class Band
    {
        public readonly float Radius, HalfWidth, Angle, BadgeX, BadgeY;

        public Band(float radius, float halfWidth, float angle, float badgeX, float badgeY)
        {
            Radius = radius;
            HalfWidth = halfWidth;
            Angle = angle;
            BadgeX = badgeX;
            BadgeY = badgeY;
        }
    }

    // Preserve the three infusion positions when adding a fourth arc.
    private static readonly Band Outside = new Band(220, 8, 41, 143, 176);
    private static readonly Band Outer = new Band(185, 8, 37, 125, 132);
    private static readonly Band Middle = new Band(154, 6.6f, 26, 107, 88);
    private static readonly Band Inner = new Band(123, 6.6f, 15, 89, 47);

    internal static float Unit(Size client)
    {
        return Math.Min(client.Height / 1360f, client.Width / 1160f);
    }

    // With badges on both sides, reserve a centre gap even at the smallest scale.
    private static float HorizontalOffset(InfusionSettings settings)
    {
        return settings.Split && settings.TrackTear ?
            Math.Max(settings.Horizontal, -12 * settings.Scale / 100f) : settings.Horizontal;
    }

    private static int BadgeHeight(InfusionSettings settings)
    {
        return settings.TrackSand ? SandOffset(settings) + 27 : AfterResources(settings) - ResourceStep + 21;
    }

    // Keep the highest badge on screen even with every resource at maximum size.
    // The overlay anchor sits 7/16 of the client height below the top edge.
    private static float VerticalOffset(InfusionSettings settings)
    {
        return Math.Max(settings.Vertical, BadgeHeight(settings) * settings.Scale / 100f - 1360 * 7 / 16);
    }

    internal static Rectangle Bounds(Size client, InfusionSettings settings)
    {
        float unit = Unit(client);
        float scale = unit * settings.Scale / 100f;
        bool fourthArc = settings.TrackFrenzy && !settings.Split;
        float offset = HorizontalOffset(settings) * unit;
        int right = (int)Math.Ceiling((fourthArc ? 255 : 220) * scale + offset);
        bool resources = settings.TrackRage || settings.TrackGlory || settings.TrackShroud || settings.TrackTear ||
            settings.TrackEclipse || settings.TrackRainOfBlades;
        int inset = settings.TrackSand ? 8 : resources ? 16 : 49;
        int left = settings.Split ? -right : (int)Math.Floor(inset * scale + offset);
        int y = (int)Math.Round(VerticalOffset(settings) * unit);
        int height = (int)Math.Ceiling((fourthArc ? 205 : 165) * scale);
        int above = Math.Max(height, (int)Math.Ceiling(BadgeHeight(settings) * scale));
        return Rectangle.FromLTRB(left, y - above, right, y + height);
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
        g.TranslateTransform(centre.X, centre.Y + VerticalOffset(settings) * unit);
        float scale = settings.Scale * unit / 100f;
        g.ScaleTransform(scale, scale);
        float spacing = HorizontalOffset(settings) * unit / scale;
        if (settings.TrackFrenzy)
            DrawRing(g, Element.Frenzy, stacks.Frenzy, settings.FrenzyMax, settings.Split,
                settings.Split ? Middle : Outside, spacing, settings.HideEmpty);
        if (settings.TrackIce)
            DrawRing(g, Element.Ice, stacks.Ice, settings.IceMax, settings.Split, Outer, spacing, settings.HideEmpty);
        if (settings.TrackLightning)
            DrawRing(g, Element.Lightning, stacks.Lightning, settings.LightningMax, false,
                settings.Split ? Outer : Middle, spacing, settings.HideEmpty);
        if (settings.TrackFire)
            DrawRing(g, Element.Fire, stacks.Fire, settings.FireMax, false,
                settings.Split ? Middle : Inner, spacing, settings.HideEmpty);
        if (settings.TrackRage && stacks.Rage >= 0 && (stacks.Rage > 0 || !settings.HideEmpty))
            DrawMeter(g, spacing + 73, -FirstResource, "RAGE " + stacks.Rage, BadgeColor(settings.RageColor, Rage),
                (float)stacks.Rage / settings.RageMax);
        if (settings.TrackGlory && stacks.Glory >= 0 && (stacks.Glory > 0 || !settings.HideEmpty))
            DrawMeter(g, spacing + 73, -FirstResource - (settings.TrackRage ? ResourceStep : 0), "GLORY",
                BadgeColor(settings.GloryColor, Glory), stacks.Glory);
        if (settings.TrackShroud && stacks.Shroud == 1)
            DrawMeter(g, spacing + 73, -ShroudOffset(settings), "SHROUD", BadgeColor(settings.ShroudColor, Shroud), 1);
        if (settings.TrackTear && (stacks.Tear == 1 || stacks.Tear == 2))
        {
            float x = settings.Split ? -(spacing + 73) : spacing + 73;
            int row = settings.Split ? FirstResource : TearOffset(settings);
            DrawMeter(g, x, -row, "TEAR " + stacks.Tear, BadgeColor(settings.TearColor, Tear), stacks.Tear / 2f);
        }
        if (settings.TrackEclipse && stacks.Eclipse == 1)
            DrawMeter(g, spacing + 73, -EclipseOffset(settings), "ECLIPSE", BadgeColor(settings.EclipseColor, Eclipse), 1);
        if (settings.TrackRainOfBlades && stacks.RainOfBladesActive)
            DrawMeter(g, spacing + 73, -RainOfBladesOffset(settings) - TimerExtra, "RAIN",
                BadgeColor(settings.RainColor, Rain), 1, stacks.RainOfBladesSeconds);
        if (settings.TrackSand && stacks.SandSeconds > 0)
            DrawSand(g, spacing + 69, -SandOffset(settings), stacks.SandSeconds);
        g.Restore(state);
    }

    // Reserve each selected row even while that resource is empty or on cooldown.
    private static int ShroudOffset(InfusionSettings settings)
    {
        return FirstResource + (settings.TrackRage ? ResourceStep : 0) + (settings.TrackGlory ? ResourceStep : 0);
    }

    private static int TearOffset(InfusionSettings settings)
    {
        return ShroudOffset(settings) + (settings.TrackShroud ? ResourceStep : 0);
    }

    private static int EclipseOffset(InfusionSettings settings)
    {
        return TearOffset(settings) + (settings.TrackTear && !settings.Split ? ResourceStep : 0);
    }

    private static int RainOfBladesOffset(InfusionSettings settings)
    {
        return EclipseOffset(settings) + (settings.TrackEclipse ? ResourceStep : 0);
    }

    // Keep space for the full two-line Rain of Blades badge even if its timer is unreadable.
    private static int AfterResources(InfusionSettings settings)
    {
        return RainOfBladesOffset(settings) + (settings.TrackRainOfBlades ? ResourceStep + 2 * TimerExtra : 0);
    }

    private static int SandOffset(InfusionSettings settings)
    {
        return AfterResources(settings) + 9;
    }

    private static void DrawSand(Graphics g, float x, float y, int seconds)
    {
        var state = g.Save();
        g.TranslateTransform(x, y);
        bool urgent = seconds <= SandWarningSeconds;
        Color accent = urgent ? Color.FromArgb(255, 100, 74) : Sand;
        var frame = new[] { new Point(-55, 0), new Point(-46, -21), new Point(46, -21),
            new Point(55, 0), new Point(46, 21), new Point(-46, 21) };
        using (var backing = new LinearGradientBrush(new Rectangle(-55, -22, 110, 44),
            urgent ? Color.FromArgb(163, 38, 25) : Color.FromArgb(74, 55, 26),
            urgent ? Color.FromArgb(70, 8, 12) : Color.FromArgb(17, 15, 18), LinearGradientMode.Vertical))
        using (var outline = new Pen(Color.FromArgb(230, 3, 6, 12), 5))
        using (var rim = new Pen(accent, 2))
        using (var sand = new SolidBrush(urgent ? Color.FromArgb(255, 213, 181) : Sand))
        using (var glass = new Pen(sand, 2))
        {
            g.DrawPolygon(outline, frame);
            g.FillPolygon(backing, frame);
            g.DrawPolygon(rim, frame);
            // Hourglass with a narrow waist and a small mound of sand.
            g.DrawLine(glass, -43, -11, -25, -11);
            g.DrawLine(glass, -43, 11, -25, 11);
            g.DrawPolygon(glass, new[] { new Point(-41, -11), new Point(-41, -6), new Point(-35, 0),
                new Point(-41, 6), new Point(-41, 11), new Point(-27, 11), new Point(-27, 6),
                new Point(-33, 0), new Point(-27, -6), new Point(-27, -11) });
            g.FillPolygon(sand, new[] { new Point(-39, 9), new Point(-34, 4), new Point(-29, 9) });
        }
        using (var glyph = new GraphicsPath())
        using (var font = new FontFamily("Segoe UI"))
        using (var format = StringFormat.GenericTypographic)
        {
            string time = String.Format("{0}:{1:00}", seconds / 60, seconds % 60);
            glyph.AddString(time, font, (int)FontStyle.Bold, 33, PointF.Empty, format);
            RectangleF box = glyph.GetBounds();
            g.TranslateTransform(13, 0);
            if (box.Width > 66) g.ScaleTransform(66 / box.Width, 1);
            g.TranslateTransform(-box.X - box.Width / 2, -box.Y - box.Height / 2);
            g.FillPath(Brushes.White, glyph);
        }
        g.Restore(state);
    }

    internal static void DrawMeter(Graphics g, float x, float y, string label, Color color, float fraction, int seconds = 0)
    {
        var state = g.Save();
        g.TranslateTransform(x, y);
        int half = 15 + (seconds > 0 ? TimerExtra : 0);
        var frame = new[] { new PointF(-50, 0), new PointF(-43, -half), new PointF(43, -half),
            new PointF(50, 0), new PointF(43, half), new PointF(-43, half) };
        using (var back = new SolidBrush(Color.FromArgb(239, 9, 15, 27)))
        using (var outline = new Pen(Color.FromArgb(220, 3, 6, 12), 4))
        using (var rim = new Pen(Color.FromArgb(fraction > 0 ? 230 : 100, color), 1.4f))
        using (var fill = new SolidBrush(Color.FromArgb(92, color)))
        using (var ink = new SolidBrush(fraction > 0 ? Color.White : Color.FromArgb(162, 180, 202)))
        using (var glyph = new GraphicsPath())
        using (var font = new FontFamily("Segoe UI"))
        using (var format = StringFormat.GenericTypographic)
        {
            g.DrawPolygon(outline, frame);
            g.FillPolygon(back, frame);
            if (fraction > 0)
            {
                var clip = g.Save();
                g.SetClip(new RectangleF(-50, -half, 100 * fraction, 2 * half));
                g.FillPolygon(fill, frame);
                g.Restore(clip);
            }
            g.DrawPolygon(rim, frame);
            glyph.AddString(label, font, (int)FontStyle.Bold, seconds > 0 ? 16 : 17, PointF.Empty, format);
            RectangleF box = glyph.GetBounds();
            var caption = g.Save();
            g.TranslateTransform(-box.X - box.Width / 2, -box.Y - box.Height / 2 - (seconds > 0 ? 12 : 0));
            g.FillPath(ink, glyph);
            g.Restore(caption);
            if (seconds > 0)
            {
                glyph.Reset();
                string time = String.Format("{0}:{1:00}", seconds / 60, seconds % 60);
                glyph.AddString(time, font, (int)FontStyle.Bold, 25, PointF.Empty, format);
                box = glyph.GetBounds();
                g.TranslateTransform(-box.X - box.Width / 2, 9 - box.Y - box.Height / 2);
                g.FillPath(Brushes.White, glyph);
            }
        }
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

        float radius = band.Radius, halfWidth = band.HalfWidth, angle = band.Angle;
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
            case Element.Frenzy:
                bright = Frenzy;
                edge = Color.FromArgb(0, 172, 81);
                shadow = Color.FromArgb(6, 62, 41);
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

        float x = band.BadgeX + spacing;
        DrawBadge(g, left ? -x : x, band.BadgeY, count, element, bright, edge);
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
            else if (element == Element.Frenzy)
            {
                // Twin chevrons keep charges distinguishable from infusions without relying on colour.
                for (int y = -10; y <= 0; y += 10)
                    icon.AddPolygon(new[] { new PointF(-9, y + 6), new PointF(0, y), new PointF(9, y + 6),
                        new PointF(9, y + 11), new PointF(0, y + 5), new PointF(-9, y + 11) });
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
