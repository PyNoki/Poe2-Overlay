using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

internal static class GroundOcr
{
    // Give all labels a consistent cap height regardless of the loot filter.
    // A single vertical strip keeps adjacent labels separate in Windows OCR.
    private const int Row = 76, Margin = 18, BatchSize = 30;

    public static async Task<string[]> ReadAsync(Bitmap frame, Rectangle[] labels)
    {
        if (frame == null) throw new ArgumentNullException("frame");
        if (labels == null) throw new ArgumentNullException("labels");
        var results = Enumerable.Repeat("", labels.Length).ToArray();
        var bounds = new Rectangle(Point.Empty, frame.Size);
        var crops = new Rectangle[labels.Length];
        var pending = new List<int>();
        for (int i = 0; i < labels.Length; i++)
        {
            Rectangle box = labels[i];
            if (box.Height < 10 || box.Width < 12 || !bounds.Contains(box))
                continue;
            box.Inflate(-Math.Max(1, box.Height / 22), -box.Height / 9);
            if (box.Width <= 0)
                continue;
            crops[i] = box;
            pending.Add(i);
        }
        // A skipped quantity must not turn a stack into a single item. Retry
        // missing left edges and unreadable gem levels at a different size.
        for (int pass = 0; pass < 2 && pending.Count != 0; pass++)
        {
            var retry = new List<int>();
            int height = pass == 0 ? 60 : 52;
            for (int first = 0; first < pending.Count; first += BatchSize)
            {
                int[] indices = pending.Skip(first).Take(BatchSize).ToArray();
                var rows = await ReadBatch(frame, crops, indices, height).ConfigureAwait(false);
                for (int j = 0; j < indices.Length; ++j)
                {
                    if (rows[j].Length != 0)
                        results[indices[j]] = rows[j];
                    if (pass == 0 && (rows[j].Length == 0 ||
                        (rows[j].IndexOf(" GEM ", StringComparison.OrdinalIgnoreCase) >= 0 &&
                         !Regex.IsMatch(rows[j], @"\bLEVEL\s*\d{1,2}\b", RegexOptions.IgnoreCase))))
                        retry.Add(indices[j]);
                }
            }
            pending = retry;
        }
        return results;
    }

    private static async Task<string[]> ReadBatch(Bitmap frame, Rectangle[] boxes, int[] indices, int height)
    {
        var left = new int[indices.Length];
        int[] widths = indices.Select(i => Math.Min(1900,
            Math.Max(1, (int)Math.Round(boxes[i].Width * (double)height / boxes[i].Height)))).ToArray();
        using (var sheet = new Bitmap(2 * Margin + widths.Max(), Row * indices.Length, PixelFormat.Format24bppRgb))
        {
            using (Graphics g = Graphics.FromImage(sheet))
            {
                g.Clear(Color.Black);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                for (int j = 0; j < indices.Length; j++)
                {
                    using (var label = Prepare(frame, boxes[indices[j]], out left[j]))
                        g.DrawImage(label, new Rectangle(Margin, j * Row + (Row - height) / 2, widths[j], height));
                }
            }
            var lines = await VendorOcr.ReadAsync(sheet).ConfigureAwait(false);
            var words = lines.SelectMany(line => line.Words)
                .ToLookup(w => (w.Bounds.Top + w.Bounds.Height / 2) / Row);
            var text = new string[indices.Length];
            for (int j = 0; j < indices.Length; j++)
            {
                var row = words[j].OrderBy(w => w.Bounds.Left).ToArray();
                int inkStart = Margin + left[j] * widths[j] / boxes[indices[j]].Width;
                text[j] = row.Length == 0 || row[0].Bounds.Left - inkStart > height * .48
                    ? "" : String.Join(" ", row.Select(w => w.Text)).Trim();
            }
            return text;
        }
    }

    private static int Light(byte[] data, int p)
    {
        return Math.Max(data[p], Math.Max(data[p + 1], data[p + 2]));
    }

    // Medium backgrounds can carry either light or dark text. Compare the
    // strokes against both margins before choosing how to amplify contrast.
    private static bool DarkText(byte[] pixels, int width, int height, int stride, out bool midtone)
    {
        int lit = 0, mid = 0, dark = 0, bright = 0, lastRow = (height - 1) * stride;
        for (int x = 0; x < width; ++x)
        {
            int top = Light(pixels, 3 * x);
            if (top > 150) lit++;
            int bottom = Light(pixels, lastRow + 3 * x);
            int low = Math.Min(top, bottom), high = Math.Max(top, bottom);
            if (low < 90 || high > 190) continue;
            mid++;
            for (int y = height / 4; y < height * 3 / 4; y++)
            {
                int value = Light(pixels, y * stride + 3 * x);
                if (value < low - 60) dark++;
                if (value > high + 60) bright++;
            }
        }
        midtone = mid * 5 > width * 3 && Math.Max(dark, bright) > width * height / 40;
        return midtone ? dark > bright : lit * 5 > width * 3;
    }

    // The brightest channel preserves cyan gems and muted tan currency.
    // Subtract the light behind each column to suppress beams crossing
    // translucent boxes.
    internal static Bitmap Prepare(Bitmap frame, Rectangle box, out int left)
    {
        int width = box.Width, height = box.Height, stride = (width * 3 + 3) & ~3;
        var pixels = new byte[stride * height];
        var src = frame.LockBits(box, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            for (int y = 0; y < height; y++)
                Marshal.Copy(IntPtr.Add(src.Scan0, y * src.Stride), pixels, y * stride, width * 3);
        }
        finally { frame.UnlockBits(src); }
        bool midtone;
        bool invert = DarkText(pixels, width, height, stride, out midtone);
        int lastRow = (height - 1) * stride;
        int first = -1;
        for (int x = 0; x < width; ++x)
        {
            int background = Math.Min(Light(pixels, 3 * x), Light(pixels, lastRow + 3 * x));
            int cutoff = invert ? 58 : Math.Max(58, background + 16);
            int bright = 0, ink = 0;
            for (int y = 0; y < height; ++y)
            {
                int p = y * stride + 3 * x;
                int v = Light(pixels, p);
                if (invert)
                    v = midtone ? Math.Max(0, 255 - 2 * v) : 255 - v;
                // A medium fill alone is not a vertical border. Counting it
                // would erase the edges of light letters near the sides.
                if (v >= 90 && (!midtone || v > cutoff))
                    ++bright;
                pixels[p] = pixels[p + 1] = pixels[p + 2] = (byte)Math.Max(0, Math.Min(255, (v - cutoff) * 2));
                if (pixels[p] > 100)
                    ink++;
            }
            // A vertical border can otherwise read as a leading digit.
            if ((x < height * .2 || x > width - height * .2) && bright >= height * .83)
            {
                for (int y = 0; y < height; ++y)
                {
                    int p = y * stride + 3 * x;
                    pixels[p] = pixels[p + 1] = pixels[p + 2] = 0;
                }
            }
            else if (ink >= height * .10 && first < 0)
                first = x;
        }
        left = Math.Max(0, first);
        var result = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        var dest = result.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        try { Marshal.Copy(pixels, 0, dest.Scan0, pixels.Length); }
        finally { result.UnlockBits(dest); }
        return result;
    }
}
