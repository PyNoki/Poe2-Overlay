using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class VendorScreenCapture
{
    private const int MaxPixels = 40000000;
    private const int MaxDimension = 16384;

    // The caller owns the bitmap and supplies the visible game region in physical screen pixels.
    internal static Bitmap Capture(Rectangle screenBounds)
    {
        ValidateBounds(screenBounds, Screen.AllScreens.Select(screen => screen.Bounds));
        var bitmap = new Bitmap(screenBounds.Width, screenBounds.Height, PixelFormat.Format24bppRgb);
        try
        {
            using (Graphics graphics = Graphics.FromImage(bitmap))
                graphics.CopyFromScreen(screenBounds.Location, Point.Empty, screenBounds.Size, CopyPixelOperation.SourceCopy);
            return bitmap;
        }
        catch (ExternalException ex)
        {
            bitmap.Dispose();
            throw new InvalidOperationException(
                "Windows could not capture the game window. Bring PoE2 forward in Windowed or Windowed Fullscreen mode and try F5 again.",
                ex);
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    internal static void ValidateBounds(Rectangle screenBounds, IEnumerable<Rectangle> monitors)
    {
        if (screenBounds.Width <= 0 || screenBounds.Height <= 0 ||
            screenBounds.Width > MaxDimension || screenBounds.Height > MaxDimension ||
            (long)screenBounds.Width * screenBounds.Height > MaxPixels)
        {
            throw new ArgumentOutOfRangeException("screenBounds", "The visible area must have a supported capture size.");
        }

        long right = (long)screenBounds.X + screenBounds.Width;
        long bottom = (long)screenBounds.Y + screenBounds.Height;
        foreach (Rectangle monitor in monitors)
        {
            if (screenBounds.Left >= monitor.Left && screenBounds.Top >= monitor.Top &&
                right <= (long)monitor.X + monitor.Width && bottom <= (long)monitor.Y + monitor.Height)
                return;
        }

        throw new ArgumentOutOfRangeException("screenBounds", "The capture area must fit entirely within one monitor.");
    }
}
