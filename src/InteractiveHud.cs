using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// The bar and wheel occupy separate layered windows. Only painted pixels
// take mouse input, and neither window can take focus from the game.
internal abstract class InteractiveHud : GameOverlay
{
    internal enum Hit { None, Arm, Live, HideBar, Hub, LootFilter, PickLoot, Trade }
    private IntPtr game;
    protected Rectangle ClientArea { get; private set; }
    protected Hit hover, pressed;

    protected InteractiveHud(string title) : base(title) { }

    protected abstract Hit TargetAt(Point point);
    protected abstract void SelectTarget(Hit hit);
    protected abstract void Repaint();

    // The caller has verified this client. A moved or resized game cancels
    // any interaction in progress, just like losing focus.
    protected void Attach(IntPtr window, Rectangle client)
    {
        if (game == window && ClientArea == client) return;
        if (Visible) Hide();
        game = window;
        ClientArea = client;
    }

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

    private bool StillFocused()
    {
        Rectangle area;
        return Visible && game != IntPtr.Zero && GameWindows.Foreground == game &&
            GameWindows.TryGetGameArea(game, out area) && area == ClientArea;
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
            Hit hit = TargetAt(new Point(unchecked((int)m.LParam.ToInt64())));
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
            if (start != Hit.None && start == hit && StillFocused()) SelectTarget(hit);
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Hit next = TargetAt(e.Location);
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

    protected void ResetPointer()
    {
        pressed = hover = Hit.None;
        if (Capture) Capture = false;
        Cursor = Cursors.Default;
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        if (!Visible) ResetPointer();
        base.OnVisibleChanged(e);
    }

    protected void UpdatePointer()
    {
        if (!Visible) return;
        try { Repaint(); }
        catch (Win32Exception) { Hide(); }
    }

    protected static void DrawEye(Graphics g, int x, int y, Color color, bool crossed)
    {
        using (var pen = new Pen(color, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var pupil = new SolidBrush(color))
        {
            g.DrawBezier(pen, x - 10, y, x - 5, y - 8, x + 5, y - 8, x + 10, y);
            g.DrawBezier(pen, x - 10, y, x - 5, y + 8, x + 5, y + 8, x + 10, y);
            g.FillEllipse(pupil, x - 3, y - 3, 6, 6);
            if (crossed) g.DrawLine(pen, x - 8, y - 8, x + 8, y + 8);
        }
    }
}
