using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

// Detect the Runes subtab by its storage layout and active button, independent
// of the player's tab name, color and item counts. All coordinates are in the
// captured image. Cells include the metal frame and exclude the upgrade slot.
internal sealed class StashGrid
{
    public string Kind = "Runes";
    public string[] GemNames = null;
    public Rectangle[] GemHeaders = null;
    public Rectangle Bounds;
    public Rectangle[] Cells;

    public static Task<StashGrid> FindAnyAsync(Bitmap frame)
    {
        return Task.Run(async () => {
            var grid = Find(frame) ?? ExtraStashGrid.Find(frame);
            return grid ?? await GemStash.FindAsync(frame).ConfigureAwait(false);
        });
    }

    // Reference panel is 801px square. First four rows have three triples.
    // The next is centered, then the first nine-wide row has two gaps.
    private static readonly int[] RowTops = { 94, 179, 264, 349, 434, 536, 621, 706 };
    private static readonly int[] Triples = { 24, 101, 177, 288, 364, 441, 551, 628, 704 };
    private static readonly int[] Centered = { 156, 233, 309, 420, 496, 573 };
    private static readonly int[] Split = { 24, 109, 194, 279, 534, 619, 704 };
    private static readonly int[] Full = { 24, 109, 194, 279, 364, 449, 534, 619, 704 };
    private static readonly int[][] Columns = { Triples, Triples, Triples, Triples, Centered, Split, Full, Full };

    private static int Scaled(int value, double scale)
    {
        return (int)Math.Round(value * scale);
    }

    public static StashGrid Find(Bitmap capture)
    {
        if (capture == null)
            throw new ArgumentNullException("capture");
        if (Math.Min(capture.Width, capture.Height) < 320)
            return null;

        Rectangle panel = new Frame(capture).FindPanel();
        if (panel.IsEmpty)
            return null;
        var cells = new Rectangle[67];
        int index = 0;
        double scale = panel.Width / 801.0;
        for (int row = 0; row < Columns.Length; row++)
        {
            int y = RowTops[row];
            foreach (int x in Columns[row])
                cells[index++] = Rectangle.FromLTRB(panel.X + Scaled(x, scale), panel.Y + Scaled(y, scale),
                    panel.X + Scaled(x + 76, scale), panel.Y + Scaled(y + 76, scale));
        }
        return new StashGrid { Bounds = panel, Cells = cells };
    }

    private sealed class Frame
    {
        private readonly int width, height, stride;
        private readonly byte[] pixels;

        public Frame(Bitmap image)
        {
            width = image.Width;
            height = image.Height;
            var bits = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                stride = Math.Abs(bits.Stride);
                pixels = new byte[stride * height];
                if (bits.Stride > 0)
                    Marshal.Copy(bits.Scan0, pixels, 0, pixels.Length);
                else
                    for (int y = 0; y < height; y++)
                        Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), pixels, y * stride, stride);
            }
            finally { image.UnlockBits(bits); }
        }

        private bool Bronze(int offset)
        {
            int r = pixels[offset + 2], g = pixels[offset + 1], b = pixels[offset];
            return r >= 40 && r <= 185 && r >= g + 3 && g >= b + 4 &&
                   5 * r >= 6 * b && 2 * r < 5 * b && 2 * r < 3 * g;
        }

        // The two nine-wide rows have a regular pitch. Measure it across
        // several separated slot borders, then verify the button and the
        // differently spaced rows above. Allow some borders to be obscured.
        public Rectangle FindPanel()
        {
            int[] centers = new int[width / 16 + 1], lengths = new int[centers.Length];
            int[] edges = { 622, 707, 693, 778 };
            int best = 0;
            Rectangle panel = Rectangle.Empty;
            for (int y = 245; y < height - 7; y++)
            {
                int n = 0, run = 0, gap = 0;
                for (int x = 0, p = y * stride; x < width; x++, p += 3)
                {
                    if (Bronze(p))
                    {
                        run += 1 + gap;
                        gap = 0;
                    }
                    else if (run > 0 && gap == 0)
                        gap = 1;
                    else
                    {
                        if (run >= 16)
                        {
                            centers[n] = 2 * (x - gap) - run;
                            lengths[n++] = run;
                        }
                        run = gap = 0;
                    }
                }
                for (int a = 0; a < n - 4; a++)
                for (int b = a + 4; b < n; b++)
                {
                    double span = (centers[b] - centers[a]) * .5;
                    if (span > height * .86)
                        break;
                    for (int slots = 8; slots >= 4; slots--)
                    {
                        double pitch = span / slots;
                        if (pitch < 33 || pitch * 9.3 > height || lengths[a] < .74 * pitch ||
                            lengths[a] > .97 * pitch || Math.Abs(lengths[a] - lengths[b]) > 3)
                            continue;

                        int aligned = 2;
                        for (int i = a + 1; i < b; i++)
                            if (Math.Abs(lengths[i] - lengths[a]) <= 3 &&
                                Math.Abs(Math.IEEERemainder((centers[i] - centers[a]) * .5, pitch)) <= 2)
                                aligned++;
                        if (aligned < 5)
                            continue;

                        double scale = pitch / 85;
                        int side = Scaled(801, scale);
                        for (int col = 0; col <= 8 - slots; col++)
                        {
                            int left = (int)Math.Round(centers[a] * .5 - (62 + col * 85) * scale);
                            if (left < -3 || left + side > width + 3)
                                continue;
                            foreach (int edge in edges)
                            {
                                int top = y - Scaled(edge, scale);
                                if (top < -4 || top + side > height + 4)
                                    continue;
                                int dy = ActiveButton(left, top, scale);
                                if (dy == int.MinValue)
                                    continue;
                                int score = CheckRows(left, top + dy, scale);
                                if (score < 6)
                                    continue;
                                score = score * 100 + slots * 10 + aligned - Math.Abs(dy);
                                if (score > best)
                                {
                                    best = score;
                                    side = Math.Min(side, Math.Min(width, height));
                                    panel = new Rectangle(Math.Max(0, Math.Min(left, width - side)),
                                        Math.Max(0, Math.Min(top + dy, height - side)), side, side);
                                }
                            }
                        }
                    }
                }
            }
            return panel;
        }

        // Selected buttons have a narrow amber stripe just below the icon.
        private int ActiveButton(int left, int top, double scale)
        {
            int best = 0, offset = int.MinValue;
            int cx = left + Scaled(246, scale), cy = top + Scaled(69, scale);
            int radius = 2 + Scaled(5, scale), half = Scaled(17, scale);
            for (int dy = -radius; dy <= radius; dy++)
            {
                int score = 0;
                for (int x = cx - half; x <= cx + half; x++)
                {
                    int p = (cy + dy) * stride + 3 * x;
                    int r = pixels[p + 2], g = pixels[p + 1], b = pixels[p];
                    if (r > 90 && 4 * r > 5 * g && 3 * b < 2 * g && g >= 40)
                        score += r - g;
                }
                if (score > best)
                {
                    offset = dy;
                    best = score;
                }
            }
            if (best <= 48 * half)
                return int.MinValue;
            // A different selected subtab can look like a grid displaced by
            // one slot. Require all five glyphs, with dark space on each side.
            for (int i = -1; i <= 5; i++)
            {
                int bright = 0;
                for (int y = 24; y < 64; y += 5)
                for (int x = 226; x < 266; x += 5)
                {
                    int p = (top + offset + Scaled(y, scale)) * stride + 3 * (left + Scaled(x + 78 * i, scale));
                    if (pixels[p + 2] > 96 && pixels[p + 1] > pixels[p])
                        bright++;
                }
                if (i == -1 || i == 5 ? bright > 6 : bright < 8)
                    return int.MinValue;
            }
            return offset;
        }

        private int CheckRows(int left, int top, double scale)
        {
            int rows = 0, radius = 1 + Scaled(2, scale);
            for (int row = 0; row < Columns.Length; row++)
            {
                int y = top + Scaled(RowTops[row] + 1, scale);
                for (int dy = -radius; dy <= radius; dy++)
                {
                    int hits = 0;
                    foreach (int x in Columns[row])
                        if (Bronze((y + dy) * stride + 3 * (left + Scaled(x + 38, scale))))
                            hits++;
                    if (3 * hits >= 2 * Columns[row].Length)
                    {
                        rows++;
                        break;
                    }
                }
            }
            return rows;
        }
    }
}
