using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class VendorMatchOverlay : Form
{
    private const int Layered = 0x80000;
    private const int Transparent = 0x20;
    private const int NoActivate = 0x08000000;
    private const int ToolWindow = 0x80;
    private static readonly Color ClearColor = Color.FromArgb(0, 255, 1);
    private static readonly Color OutlineShadow = Color.FromArgb(42, 10, 61);
    private static readonly Color OutlinePurple = Color.FromArgb(206, 64, 255);
    private static readonly Rectangle[] NoMatches = new Rectangle[0];
    private Rectangle[] matches = NoMatches;

    public VendorMatchOverlay()
    {
        Text = "PoE2 vendor matches";
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = ClearColor;
        TransparencyKey = ClearColor;
        DoubleBuffered = true;
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= Layered | Transparent | NoActivate | ToolWindow;
            return parameters;
        }
    }

    public void ShowMatches(Rectangle[] screenMatches)
    {
        Rectangle[] valid = screenMatches == null ? NoMatches : Array.FindAll(screenMatches,
            bounds => bounds.Width >= 8 && bounds.Height >= 8);
        if (valid.Length == 0)
        {
            matches = NoMatches;
            Hide();
            return;
        }

        Rectangle frame = valid[0];
        for (int index = 1; index < valid.Length; index++)
            frame = Rectangle.Union(frame, valid[index]);

        for (int index = 0; index < valid.Length; index++)
            valid[index].Offset(-frame.Left, -frame.Top);
        matches = valid;
        Bounds = frame;
        Invalidate();
        if (!Visible)
            Show();
        Update();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.None;
        using (var shadow = new Pen(OutlineShadow, 6))
        using (var purple = new Pen(OutlinePurple, 4))
        {
            foreach (Rectangle match in matches)
            {
                Rectangle outline = match;
                outline.Inflate(-3, -3);
                e.Graphics.DrawRectangle(shadow, outline);
                e.Graphics.DrawRectangle(purple, outline);
            }
        }
    }
}
