using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class DeskTheme
{
    internal static readonly Color Canvas = Color.FromArgb(13, 11, 18);
    internal static readonly Color Rail = Color.FromArgb(21, 17, 30);
    internal static readonly Color Surface = Color.FromArgb(28, 23, 38);
    internal static readonly Color Raised = Color.FromArgb(44, 36, 59);
    internal static readonly Color Stroke = Color.FromArgb(61, 51, 79);
    internal static readonly Color Selection = Color.FromArgb(59, 42, 86);
    internal static readonly Color Hover = Color.FromArgb(52, 42, 68);
    internal static readonly Color Ink = Color.FromArgb(246, 243, 252);
    internal static readonly Color Muted = Color.FromArgb(189, 178, 206);
    internal static readonly Color Accent = Color.FromArgb(204, 174, 255);
    internal static readonly Color Mint = Color.FromArgb(126, 227, 194);
    internal static readonly Color Rose = Color.FromArgb(255, 149, 172);
    internal static readonly Font Symbols = new Font("Segoe MDL2 Assets", 16, GraphicsUnit.Pixel);

    internal static GraphicsPath Round(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        int d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        if (d < 2) { path.AddRectangle(bounds); return path; }
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    internal static void Box(Graphics g, Rectangle bounds, int radius, Color fill, Color edge)
    {
        if (bounds.Width < 2 || bounds.Height < 2) return;
        bounds.Width--; bounds.Height--;
        var previous = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var shape = Round(bounds, radius))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(edge))
        {
            g.FillPath(brush, shape);
            g.DrawPath(pen, shape);
        }
        g.SmoothingMode = previous;
    }

    internal const TextFormatFlags Line = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
        TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr window, string theme, string id);
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    internal static void Dark(Control control)
    {
        EventHandler apply = delegate {
            SetWindowTheme(control.Handle, "DarkMode_Explorer", null);
            if (control is Form)
            {
                int active = 1;
                if (DwmSetWindowAttribute(control.Handle, 20, ref active, 4) < 0)
                    DwmSetWindowAttribute(control.Handle, 19, ref active, 4);
                int caption = ColorTranslator.ToWin32(Rail);
                DwmSetWindowAttribute(control.Handle, 35, ref caption, 4);
            }
        };
        control.HandleCreated += apply;
        if (control.IsHandleCreated) apply(control, EventArgs.Empty);
        // WinForms paints the two step buttons separately, even with a dark window theme.
        // Keep the numeric editor, repeat timing and keyboard behavior native.
        if (control is NumericUpDown)
            foreach (Control part in control.Controls)
                if (!(part is TextBoxBase))
                {
                    part.Paint -= PaintSteps;
                    part.Paint += PaintSteps;
                }
    }

    private static void PaintSteps(object sender, PaintEventArgs e)
    {
        var arrows = (Control)sender;
        int half = arrows.Height / 2, x = arrows.Width / 2;
        int radius = Math.Max(2, Math.Min(x, half) * 2 / 5);
        var g = e.Graphics;
        g.Clear(Raised);
        Point mouse = arrows.PointToClient(Cursor.Position);
        if (arrows.Enabled && arrows.ClientRectangle.Contains(mouse))
            using (var fill = new SolidBrush(arrows.Capture ? Selection : Stroke))
                g.FillRectangle(fill, 0, mouse.Y < half ? 0 : half, arrows.Width, half);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(arrows.Enabled ? Accent : Muted, Math.Max(1.3f, radius * .4f)))
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int y = half + sign * half / 2;
                int low = y - sign * radius / 2;
                g.DrawLines(pen, new[] { new Point(x - radius, low), new Point(x, low + sign * radius),
                    new Point(x + radius, low) });
            }
    }

    internal static void Menu(ContextMenuStrip menu)
    {
        menu.BackColor = Surface;
        menu.ForeColor = Ink;
        menu.Renderer = new MenuRenderer();
        menu.Font = new Font("Segoe UI", 10);
        menu.ItemAdded += delegate(object sender, ToolStripItemEventArgs e) {
            if (e.Item is ToolStripMenuItem) e.Item.Padding = new Padding(2, 5, 4, 5);
        };
    }

    private sealed class MenuRenderer : ToolStripProfessionalRenderer
    {
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) {}
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Surface); }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var pen = new Pen(Stroke))
                e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Selected && e.Item.Enabled)
                Box(e.Graphics, new Rectangle(3, 1, e.Item.Width - 6, e.Item.Height - 2), 5, Selection, Selection);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = !e.Item.Enabled ? Muted : e.Item.Selected ? Accent : Ink;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (var pen = new Pen(Stroke))
                e.Graphics.DrawLine(pen, 8, e.Item.Height / 2, e.Item.Width - 8, e.Item.Height / 2);
        }
    }
}

internal class DeskButton : Button
{
    private bool hot, pressed, primary;
    internal bool Primary { get { return primary; } set { primary = value; Invalidate(); } }
    internal string Glyph { get; set; }
    internal bool Quiet { get; set; }
    internal bool Danger { get; set; }

    public DeskButton()
    {
        DoubleBuffered = true;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        UseVisualStyleBackColor = false;
        MinimumSize = new Size(0, 31);
        ForeColor = DeskTheme.Ink;
        BackColor = DeskTheme.Raised;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var size = base.GetPreferredSize(proposedSize);
        int width = TextRenderer.MeasureText(Text, Font).Width + 18 + (String.IsNullOrEmpty(Glyph) ? 0 : 23);
        return new Size(Math.Max(width, size.Width), Math.Max(31, size.Height));
    }

    protected override void OnMouseEnter(EventArgs e) { hot = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hot = pressed = false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { pressed = true; base.OnMouseDown(e); Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; base.OnMouseUp(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Color parent = Parent == null ? DeskTheme.Surface : Parent.BackColor;
        g.Clear(parent);
        Color fill = !Enabled ? Color.FromArgb(39, 33, 49) :
            Primary ? (pressed ? Color.FromArgb(177, 137, 245) : hot ? Color.FromArgb(222, 202, 255) : DeskTheme.Accent) :
            pressed ? DeskTheme.Selection : hot ? DeskTheme.Hover : Quiet ? parent : DeskTheme.Raised;
        Color text = !Enabled ? Color.FromArgb(160, 149, 179) : Primary ? DeskTheme.Rail :
            Danger ? DeskTheme.Rose : Quiet ? DeskTheme.Accent : ForeColor;
        Color border = Focused && ShowFocusCues ? DeskTheme.Ink : !Enabled || Primary || Quiet ? fill :
            hot ? DeskTheme.Accent : Color.FromArgb(78, 65, 100);
        DeskTheme.Box(g, ClientRectangle, 7, fill, border);
        var area = new Rectangle(3, 0, Width - 6, Height);
        var flags = DeskTheme.Line | TextFormatFlags.HorizontalCenter;
        if (!String.IsNullOrEmpty(Glyph))
        {
            var measure = new Size(Int32.MaxValue, Int32.MaxValue);
            int x = String.IsNullOrEmpty(Text) ? Width/2 - 9 :
                Math.Max(3, (Width - TextRenderer.MeasureText(g, Text, Font, measure, DeskTheme.Line & ~TextFormatFlags.EndEllipsis).Width - 23)/2);
            TextRenderer.DrawText(g, Glyph, DeskTheme.Symbols, new Rectangle(x, 0, 18, Height), text,
                DeskTheme.Line | TextFormatFlags.HorizontalCenter);
            if (String.IsNullOrEmpty(Text)) return;
            area = new Rectangle(x + 23, 0, Math.Max(1, Width - x - 25), Height);
            flags = DeskTheme.Line;
        }
        TextRenderer.DrawText(g, Text, Font, area, text, flags);
    }
}

internal sealed class DeskCheck : CheckBox
{
    public DeskCheck()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        FlatStyle = FlatStyle.Flat;
        UseVisualStyleBackColor = false;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        Size size = base.GetPreferredSize(proposedSize);
        return new Size(size.Width + 9, Math.Max(size.Height, 22));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        // Flat checkboxes can reuse another control's buffer without erasing it.
        g.Clear(BackColor);
        int top = (Height - 15) / 2;
        Color ink = Enabled ? ForeColor : Color.FromArgb(164, 154, 181);
        Color stroke = Enabled && (Checked || Focused) ? DeskTheme.Accent : DeskTheme.Muted;
        DeskTheme.Box(g, new Rectangle(1, top, 15, 15), 4, Checked ? stroke : DeskTheme.Canvas, stroke);
        if (Checked)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(DeskTheme.Rail, 1.8f))
            {
                if (CheckState == CheckState.Indeterminate) g.DrawLine(pen, 4, top + 7, 12, top + 7);
                else g.DrawLines(pen, new[] { new Point(4, top+7), new Point(7, top+10), new Point(12, top+4) });
            }
        }
        TextRenderer.DrawText(g, Text, Font, new Rectangle(24, 0, Width-24, Height), ink, DeskTheme.Line);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle, ink, BackColor);
    }
}

internal sealed class DeskCard : Panel
{
    internal bool Field { get; private set; }

    internal DeskCard(bool field = false)
    {
        Field = field;
        BackColor = field ? DeskTheme.Canvas : DeskTheme.Surface;
        ForeColor = DeskTheme.Ink;
        DoubleBuffered = true;
        ResizeRedraw = true;
        Margin = Padding.Empty;
        Padding = new Padding(field ? 10 : 12);
        Enter += delegate { Invalidate(); };
        Leave += delegate { Invalidate(); };
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent == null ? DeskTheme.Canvas : Parent.BackColor);
        DeskTheme.Box(e.Graphics, ClientRectangle, Field ? 7 : 13, BackColor,
            Field && ContainsFocus ? DeskTheme.Accent : DeskTheme.Stroke);
    }
}

internal sealed class DeskCombo : ComboBox
{
    internal DeskCombo()
    {
        BackColor = DeskTheme.Canvas;
        ForeColor = DeskTheme.Ink;
        FlatStyle = FlatStyle.Flat;
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 23;
        DeskTheme.Dark(this);
    }

    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        Invalidate();
    }

    protected override void OnDropDownStyleChanged(EventArgs e)
    {
        base.OnDropDownStyleChanged(e);
        // The native edit control must keep control of selection, paste and autocomplete.
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw, DropDownStyle == ComboBoxStyle.DropDownList);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent == null ? DeskTheme.Surface : Parent.BackColor);
        DeskTheme.Box(g, ClientRectangle, 5, BackColor, ContainsFocus ? DeskTheme.Accent : DeskTheme.Stroke);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(7, 0, Math.Max(0, Width-29), Height),
            Enabled ? ForeColor : DeskTheme.Muted, DeskTheme.Line);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int x = Width - 12, y = Height / 2;
        using (var pen = new Pen(ContainsFocus ? DeskTheme.Accent : DeskTheme.Muted, 1.4f))
            g.DrawLines(pen, new[] { new Point(x-4, y-2), new Point(x, y+2), new Point(x+4, y-2) });
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        var active = (e.State & DrawItemState.Selected) != 0;
        using (var brush = new SolidBrush(active ? DeskTheme.Selection : BackColor))
            e.Graphics.FillRectangle(brush, e.Bounds);
        var area = e.Bounds;
        area.Inflate(-5, 0);
        string label = e.Index < 0 ? Text : GetItemText(Items[e.Index]);
        TextRenderer.DrawText(e.Graphics, label, Font, area, Enabled ? ForeColor : DeskTheme.Muted, DeskTheme.Line);
    }
}

internal sealed class DeskNumber : NumericUpDown
{
    internal DeskNumber()
    {
        BackColor = DeskTheme.Canvas;
        ForeColor = DeskTheme.Ink;
        BorderStyle = BorderStyle.FixedSingle;
        DeskTheme.Dark(this);
    }
}
