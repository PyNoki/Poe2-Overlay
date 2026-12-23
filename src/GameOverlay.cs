using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal abstract class GameOverlay : Form
{
    protected GameOverlay(string title)
    {
        Text = title;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            // Layered, click-through, non-activating tool window.
            p.ExStyle |= 0x80000 | 0x20 | 0x08000000 | 0x80;
            return p;
        }
    }

    // Preserve per-pixel alpha so the outer glow fades into the game without a colour key.
    protected void PaintLayer(Bitmap image, Point location, byte opacity)
    {
        IntPtr surface = CreateCompatibleDC(IntPtr.Zero);
        if (surface == IntPtr.Zero)
            throw new Win32Exception();
        IntPtr bitmap = IntPtr.Zero, previous = IntPtr.Zero;
        try
        {
            bitmap = image.GetHbitmap(Color.FromArgb(0));
            previous = SelectObject(surface, bitmap);
            if (previous == IntPtr.Zero)
                throw new Win32Exception();
            Size size = image.Size;
            var origin = Point.Empty;
            var blend = new Blend { ConstantAlpha = opacity, AlphaFormat = 1 };
            if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref location, ref size,
                surface, ref origin, 0, ref blend, 2))
                throw new Win32Exception();
        }
        finally
        {
            if (previous != IntPtr.Zero)
                SelectObject(surface, previous);
            if (bitmap != IntPtr.Zero)
                DeleteObject(bitmap);
            DeleteDC(surface);
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Blend
    {
        public byte Operation, Flags, ConstantAlpha, AlphaFormat;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr desktop, ref Point destination,
        ref Size size, IntPtr source, ref Point origin, int key, ref Blend blend, int flags);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);
}
