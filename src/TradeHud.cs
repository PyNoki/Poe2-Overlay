using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

// The browser is authoritative. Neither a click nor a shortcut changes the
// displayed arm or search state until the linked tab reports the change.
internal sealed class TradeHud : GameOverlay
{
    internal enum Hit { None, Arm, Live }
    private const int WidthUnits = 410, HeightUnits = 58;
    private static readonly Rectangle ArmButton = new Rectangle(239, 11, 72, 36);
    private static readonly Rectangle LiveButton = new Rectangle(317, 11, 84, 36);
    private IntPtr game;
    private Rectangle client;
    private float scale;
    private bool armed, live;
    private string state, shortcut;
    private int tenths;
    private Hit hover, pressed;
    internal event Action ToggleArm;
    internal event Action ToggleLive;

    internal TradeHud() : base("Live Search controls") { }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams p = base.CreateParams;
            // Keep WS_EX_NOACTIVATE and per-pixel transparency, but receive
            // clicks over our painted controls instead of passing them to PoE2.
            p.ExStyle &= ~0x20;
            return p;
        }
    }

    private static bool EnabledFor(Hit hit, string state, bool live)
    {
        return state != "pending" && (hit == Hit.Arm || live || (state != "limited" && state != "error"));
    }

    internal static Hit HitTest(Point point, float scale, string state, bool live)
    {
        if (scale <= 0) return Hit.None;
        var p = new Point((int)Math.Floor(point.X / scale), (int)Math.Floor(point.Y / scale));
        Hit hit = ArmButton.Contains(p) ? Hit.Arm : LiveButton.Contains(p) ? Hit.Live : Hit.None;
        return EnabledFor(hit, state, live) ? hit : Hit.None;
    }

    private bool StillFocused()
    {
        Rectangle area;
        return Visible && game != IntPtr.Zero && GameWindows.Foreground == game &&
            GameWindows.TryGetGameArea(game, out area) && area == client;
    }

    // Handle the press directly so WinForms never tries to focus a child button.
    protected override void WndProc(ref Message m)
    {
        const int mouseActivate = 0x21, leftDown = 0x201, leftUp = 0x202, doubleClick = 0x203;
        if (m.Msg == mouseActivate)
        {
            m.Result = new IntPtr(3); // MA_NOACTIVATE
            return;
        }
        if (m.Msg == doubleClick) return;
        if (m.Msg == leftDown || m.Msg == leftUp)
        {
            if (!StillFocused()) { Hide(); return; }
            Hit hit = HitTest(new Point(unchecked((int)m.LParam.ToInt64())), scale, state, live);
            if (m.Msg == leftDown)
            {
                pressed = hit;
                Capture = hit != Hit.None;
                UpdatePointer();
                return;
            }
            Hit start = pressed;
            pressed = Hit.None;
            Capture = false;
            UpdatePointer();
            if (start == hit && StillFocused())
            {
                if (hit == Hit.Arm && ToggleArm != null) ToggleArm();
                if (hit == Hit.Live && ToggleLive != null) ToggleLive();
            }
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Hit next = HitTest(e.Location, scale, state, live);
        if (hover == next) return;
        hover = next;
        Cursor = hover == Hit.None ? Cursors.Default : Cursors.Hand;
        UpdatePointer();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hover == Hit.None) return;
        hover = Hit.None;
        Cursor = Cursors.Default;
        UpdatePointer();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture) pressed = Hit.None;
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        if (!Visible)
        {
            pressed = hover = Hit.None;
            if (Capture) Capture = false;
            Cursor = Cursors.Default;
        }
        base.OnVisibleChanged(e);
    }

    internal static bool Fits(Rectangle client)
    {
        return client.Width >= 360 && client.Height >= 220;
    }

    internal void Present(Rectangle client, bool armed, bool live, string state, int leftMs, string shortcut)
    {
        if (IsDisposed) return;
        IntPtr window = GameWindows.Foreground;
        Rectangle area;
        if (!Fits(client) ||
            !GameWindows.TryGetGameArea(window, out area) || area != client)
        {
            if (Visible) Hide();
            return;
        }
        int next = state == "pause" ? (int)Math.Ceiling(Math.Max(0, leftMs) / 100.0) : 0;
        if (Visible && game == window && this.client == client && this.armed == armed && this.live == live &&
            this.state == state && this.shortcut == shortcut && tenths == next) return;
        if (game != window || this.client != client || this.armed != armed || this.live != live || state == "pending")
        {
            pressed = hover = Hit.None;
            if (Capture) Capture = false;
            Cursor = Cursors.Default;
        }
        game = window;
        this.client = client;
        this.armed = armed;
        this.live = live;
        this.state = state;
        this.shortcut = shortcut;
        tenths = next;
        scale = Math.Min((client.Width - 16) / (float)WidthUnits, Math.Max(.9f, Math.Min(2.5f, client.Height / 1080f)));
        Repaint();
    }

    private void UpdatePointer()
    {
        if (!Visible) return;
        try { Repaint(); }
        catch (Win32Exception) { Hide(); }
    }

    private void Repaint()
    {
        using (Bitmap image = Render(scale, armed, live, state, tenths, shortcut, hover, pressed))
        {
            var location = new Point(client.Left + (client.Width - image.Width) / 2,
                client.Top + (int)Math.Round(10 * scale));
            PaintLayer(image, location, 255);
        }
        if (!Visible) Show();
    }

    private static GraphicsPath RoundBox(Rectangle box, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        path.AddArc(box.Left, box.Top, d, d, 180, 90);
        path.AddArc(box.Right - d, box.Top, d, d, 270, 90);
        path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90);
        path.AddArc(box.Left, box.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    internal static string StateLabel(string state, int tenths)
    {
        switch (state)
        {
            case "search": return "Searching";
            case "wait": return "Waiting";
            case "pause":
                int seconds = (int)Math.Ceiling(tenths / 10.0);
                return "Paused " + (tenths < 600 ? (tenths / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + "s" :
                    (seconds / 60) + ":" + (seconds % 60).ToString("00", CultureInfo.InvariantCulture));
            case "limited": return "Rate limited";
            case "off": return "Filter off";
            case "pending": return "Updating…";
            default: return "Unavailable";
        }
    }

    internal static Bitmap Render(float scale, bool armed, bool live, string state, int tenths,
        string shortcut, Hit hover = Hit.None, Hit pressed = Hit.None)
    {
        Color green = Color.FromArgb(112, 236, 195), muted = Color.FromArgb(205, 196, 217);
        Color amber = Color.FromArgb(255, 205, 126), lilac = Color.FromArgb(220, 195, 255);
        var image = new Bitmap((int)Math.Ceiling(WidthUnits * scale), (int)Math.Ceiling(HeightUnits * scale),
            PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(image))
        using (var panel = RoundBox(new Rectangle(2, 2, WidthUnits - 4, HeightUnits - 4), 12))
        using (var fill = new SolidBrush(Color.FromArgb(245, 23, 19, 32)))
        using (var edge = new Pen(Color.FromArgb(155, 148, 123, 178), 1))
        using (var body = new Font("Segoe UI", 14, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var small = new Font("Segoe UI", 12, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var format = new StringFormat { LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
        {
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.FillPath(fill, panel);
            g.DrawPath(edge, panel);
            fill.Color = armed ? green : muted;
            g.FillEllipse(fill, 14, 15, 8, 8);
            g.DrawString(armed ? "Armed" : "Disarmed", body, fill, new RectangleF(26, 8, 80, 21), format);
            fill.Color = live ? green : muted;
            g.FillEllipse(fill, 134, 15, 8, 8);
            g.DrawString(live ? "Live on" : "Live off", body, fill, new RectangleF(146, 8, 88, 21), format);
            fill.Color = lilac;
            g.DrawString(String.IsNullOrEmpty(shortcut) ? "Click to toggle" : shortcut, small, fill,
                new RectangleF(13, 28, 119, 20), format);
            fill.Color = state == "search" ? green : state == "error" ? Color.LightSalmon :
                state == "limited" || state == "pause" ? amber : muted;
            g.DrawString(StateLabel(state, tenths), small, fill, new RectangleF(132, 28, 107, 20), format);
            format.Alignment = StringAlignment.Center;
            foreach (Hit hit in new[] { Hit.Arm, Hit.Live })
            {
                Rectangle box = hit == Hit.Arm ? ArmButton : LiveButton;
                string label = hit == Hit.Arm ? (armed ? "Disarm" : "Arm") : (live ? "Stop live" : "Start live");
                using (var button = RoundBox(box, 8))
                {
                    bool enabled = EnabledFor(hit, state, live);
                    fill.Color = !enabled ? Color.FromArgb(43, 38, 54) :
                        hover != hit ? Color.FromArgb(60, 47, 79) : pressed == hit ? Color.FromArgb(84, 51, 110) :
                        Color.FromArgb(104, 72, 142);
                    g.FillPath(fill, button);
                    g.DrawPath(edge, button);
                    fill.Color = enabled ? Color.White : muted;
                    g.DrawString(label, body, fill, box, format);
                }
            }
        }
        return image;
    }
}
