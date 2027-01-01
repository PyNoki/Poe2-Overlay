using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal static class LootTheme
{
    internal static readonly Color Bg = DeskTheme.Canvas;
    internal static readonly Color Panel = DeskTheme.Surface;
    internal static readonly Color Raised = DeskTheme.Raised;
    internal static readonly Color Edge = DeskTheme.Stroke;
    internal static readonly Color Selected = DeskTheme.Selection;
    internal static readonly Color Text = DeskTheme.Ink;
    internal static readonly Color Muted = DeskTheme.Muted;
    internal static readonly Color Accent = DeskTheme.Accent;
    internal static readonly Color Mint = DeskTheme.Mint;
    internal static readonly Color Gold = Color.FromArgb(255, 206, 134);
    internal static readonly Color Rose = DeskTheme.Rose;

    internal static DeskButton Button(string text, bool primary = false, string glyph = null)
    {
        return new DeskButton { Text = text, Primary = primary, Glyph = glyph, UseMnemonic = false,
            MinimumSize = Size.Empty, Font = new Font("Segoe UI Semibold", 9f) };
    }

    // These buttons display the actual game label or a selected color chip.
    // Keep their colors, square borders and images independent of the app theme.
    internal static Button Sample(string text)
    {
        var button = new DarkButton {
            Text = text, FlatStyle = FlatStyle.Flat, ForeColor = Text, BackColor = Raised,
            Cursor = Cursors.Hand, UseVisualStyleBackColor = false, UseMnemonic = false,
            Font = new Font("Segoe UI Semibold", 9f)
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Edge;
        button.FlatAppearance.MouseDownBackColor = Color.FromArgb(91, 69, 118);
        return button;
    }

    // Windows draws disabled captions nearly black, even on a dark button.
    private sealed class DarkButton : Button
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled) { base.OnPaint(e); return; }
            e.Graphics.Clear(DeskTheme.Raised);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Color.FromArgb(157, 147, 174),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    internal static Button Tab(string text)
    {
        var button = new TabButton { Text = text, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
            Font = new Font("Segoe UI Semibold", 9f), UseMnemonic = false, UseVisualStyleBackColor = false };
        button.FlatAppearance.BorderSize = 0;
        return button;
    }

    private sealed class TabButton : Button
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            Color parent = Parent == null ? Panel : Parent.BackColor;
            e.Graphics.Clear(parent);
            Color fill = BackColor == Selected ? Selected :
                ClientRectangle.Contains(PointToClient(Cursor.Position)) ? DeskTheme.Hover : parent;
            DeskTheme.Box(e.Graphics, ClientRectangle, 6, fill, Focused && ShowFocusCues ? Accent : fill);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor,
                DeskTheme.Line | TextFormatFlags.HorizontalCenter);
        }
    }

    internal static Label Label(string text, float points = 9f, bool bold = false)
    {
        return new Label { Text = text, ForeColor = Text, BackColor = Color.Transparent, AutoSize = true,
            UseMnemonic = false, Font = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", points) };
    }

    internal static ComboBox Picker()
    {
        var picker = new DarkPicker { BackColor = Bg, ForeColor = Text, DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat, MaxDropDownItems = 16, IntegralHeight = true, Cursor = Cursors.Hand };
        DeskTheme.Dark(picker);
        return picker;
    }

    private sealed class DarkPicker : ComboBox
    {
        internal DarkPicker()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent == null ? Panel : Parent.BackColor);
            DeskTheme.Box(e.Graphics, ClientRectangle, 5, BackColor, Focused ? Accent : Edge);
            int pad = Math.Max(5, Font.Height / 3);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(pad + 2, 0, Math.Max(0, Width - pad * 5 - 2), Height),
                Enabled ? ForeColor : Muted, DeskTheme.Line);
            int x = Width - pad * 2, y = Height / 2;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Focused ? Accent : Muted, 1.4f))
                e.Graphics.DrawLines(pen, new[] { new Point(x - pad + 1, y - pad / 2), new Point(x, y + pad / 2),
                    new Point(x + pad - 1, y - pad / 2) });
        }

        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            base.OnSelectedIndexChanged(e);
            Invalidate();
        }
    }

    internal static void StyleButton(Button button, LootStyle style)
    {
        button.BackColor = ColorTranslator.FromHtml(style.BackgroundColor);
        button.ForeColor = ColorTranslator.FromHtml(style.TextColor);
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = ColorTranslator.FromHtml(style.BorderColor);
        button.FlatAppearance.MouseOverBackColor = button.BackColor.GetBrightness() > .5f ?
            ControlPaint.Dark(button.BackColor, .04f) : ControlPaint.Light(button.BackColor, .15f);
    }
}
