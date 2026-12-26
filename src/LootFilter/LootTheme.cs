using System;
using System.Drawing;
using System.Windows.Forms;

internal static class LootTheme
{
    internal static readonly Color Bg = Color.FromArgb(22, 20, 31);
    internal static readonly Color Panel = Color.FromArgb(33, 30, 44);
    internal static readonly Color Raised = Color.FromArgb(49, 44, 66);
    internal static readonly Color Edge = Color.FromArgb(73, 63, 91);
    internal static readonly Color Text = Color.FromArgb(247, 244, 253);
    internal static readonly Color Muted = Color.FromArgb(190, 181, 207);
    internal static readonly Color Accent = Color.FromArgb(203, 165, 255);
    internal static readonly Color Mint = Color.FromArgb(120, 227, 195);
    internal static readonly Color Gold = Color.FromArgb(255, 206, 134);
    internal static readonly Color Rose = Color.FromArgb(255, 155, 161);

    internal static Button Button(string text)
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
            e.Graphics.Clear(Color.FromArgb(46, 41, 59));
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Color.FromArgb(157, 147, 174),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    internal static Label Label(string text, float points = 9f, bool bold = false)
    {
        return new Label { Text = text, ForeColor = Text, BackColor = Color.Transparent, AutoSize = true,
            UseMnemonic = false, Font = new Font("Segoe UI", points, bold ? FontStyle.Bold : FontStyle.Regular) };
    }

    internal static ComboBox Picker()
    {
        var picker = new DarkPicker { BackColor = Raised, ForeColor = Text, DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat, MaxDropDownItems = 16, IntegralHeight = true, Cursor = Cursors.Hand };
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
            e.Graphics.Clear(BackColor);
            ControlPaint.DrawBorder(e.Graphics, ClientRectangle, Focused ? Accent : Edge, ButtonBorderStyle.Solid);
            int pad = Math.Max(5, Font.Height / 3);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(pad, 0, Math.Max(0, Width - pad * 6), Height),
                Enabled ? ForeColor : Muted, TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            int x = Width - pad * 2, y = Height / 2;
            using (var pen = new Pen(Muted, 1.5f))
                e.Graphics.DrawLines(pen, new[] { new Point(x - 4, y - 2), new Point(x, y + 2), new Point(x + 4, y - 2) });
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

    internal static void Emphasize(Button button, Color color)
    {
        button.ForeColor = Bg;
        button.BackColor = color;
        button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(color, .25f);
        button.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(color, .08f);
    }
}
