using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

// Level-grouped gem storage. Neither the tab's name nor the stored-item
// total identifies the gems in view. A group can wrap to several rows.
internal static class GemStash
{
    public static async Task<StashGrid> FindAsync(Bitmap frame)
    {
        if (frame == null) throw new ArgumentNullException("frame");
        if (frame.Width < 300 || frame.Height < 180) return null;
        var panel = new Panel(frame);
        Rectangle[] bars = panel.Headers();
        if (bars.Length < 2) return null;

        var labels = bars.Select(r => new Rectangle(r.Left, r.Top, r.Width * 12 / 100, r.Height)).ToArray();
        // Read the level independently from the full title as well. Small
        // lettering often joins a digit to the preceding word.
        var digits = bars.Select(r => new Rectangle(r.Left + Round(r.Width * .0745), r.Top,
            Round(r.Width * .044), r.Height)).ToArray();
        string[] titles = await GroundOcr.ReadAsync(frame, labels.Concat(digits).ToArray()).ConfigureAwait(false);
        int[] levels = titles.Take(labels.Length).Select(Level).ToArray();
        if (levels.Count(n => n > 0) < 2) return null;
        for (int i = 0; i < levels.Length; i++)
        {
            int number = Level("LEVEL " + titles[i + labels.Length]);
            if (levels[i] == 0) levels[i] = number;
            else if (number != 0 && levels[i] != number) levels[i] = 0;
        }

        // A single misread header could misprice the entire group. Don't
        // assign a level by position, or reuse a level seen on another row.
        var gems = RitualIcons.UncutGems.Where(i => i.Detail != null).ToArray();
        var cells = new List<Rectangle>();
        var names = new List<string>();
        var headers = new List<Rectangle>();
        Rectangle bounds = Rectangle.Union(bars.First(), bars.Last());
        double pitch = bars.Select(b => b.Width).OrderBy(w => w).ElementAt(bars.Length / 2) / 12.02;
        int left = bars.Select(b => b.Right).OrderBy(x => x).ElementAt(bars.Length / 2) - Round(pitch * 12.07);
        if (left < 0 || left + Round(11 * pitch) + Round(pitch) > frame.Width) return null;
        for (int group = 0; group < bars.Length; group++)
        {
            int level = levels[group];
            if (level > 0 && levels.Count(n => n == level) > 1) level = 0;
            var bar = bars[group];
            int limit = group + 1 == bars.Length ? frame.Height : bars[group + 1].Top;
            for (int row = 0; ; row++)
            {
                int top = bar.Top + Round((row + .48) * pitch);
                int size = Round(pitch);
                if (top + size > limit || !panel.HasGrid(left, top, pitch)) break;
                for (int col = 0; col < 12; col++)
                {
                    var cell = new Rectangle(left + Round(col * pitch), top, size, size);
                    if (!panel.Occupied(cell)) continue;
                    cells.Add(cell);
                    names.Add(level == 0 ? null : Identify(frame, cell, level, gems));
                    headers.Add(bar);
                    bounds = Rectangle.Union(bounds, cell);
                }
            }
        }
        if (cells.Count == 0) return null;
        return new StashGrid { Kind = "Gem", Bounds = bounds, Cells = cells.ToArray(),
            GemNames = names.ToArray(), GemHeaders = headers.ToArray() };
    }

    private static int Round(double n) { return (int)Math.Round(n); }

    private static int Level(string text)
    {
        var m = Regex.Match(text, @"^LEVEL\s*([1-9]|1\d|20)$", RegexOptions.IgnoreCase);
        return m.Success ? Int32.Parse(m.Groups[1].Value) : 0;
    }

    // Compare only the upper artwork, above the Roman level stamp. Include
    // all uncut gem types in the comparison even if a type lacks this level.
    private static string Identify(Bitmap frame, Rectangle cell, int level, RitualIcon[] gems)
    {
        if (gems.Length == 0) return null;
        int[] errors = Enumerable.Repeat(Int32.MaxValue, gems.Length).ToArray();
        // Fractional scaling rounds cell boundaries independently. On weak
        // matches try neighbouring pixels and retain competing matches too.
        for (int pass = 0; pass < 2; pass++)
        {
            for (int dy = -pass; dy <= pass; dy++)
            for (int dx = -pass; dx <= pass; dx++)
            {
                if (pass > 0 && dx == 0 && dy == 0) continue;
                Rectangle box = cell;
                box.Offset(dx, dy);
                var bits = RitualFeatures.Describe(frame, box, 1, 1, false, true);
                if (bits == null) continue;
                for (int j = 0; j < gems.Length; j++)
                {
                    int distance = 0;
                    for (int i = 0; i < bits.Length; i++)
                        for (int x = bits[i] ^ gems[j].Detail[i]; x != 0; x &= x - 1)
                            distance++;
                    errors[j] = Math.Min(errors[j], distance);
                }
            }
            if (errors.Min() < 390 || errors.Min() > 670) break;
        }
        int error = errors.Min();
        if (error > 445 || errors.Count(n => n < error + 115) != 1) return null;
        var best = gems[Array.IndexOf(errors, error)];
        string suffix = " (Level " + level + ")";
        return best.SharedNames.FirstOrDefault(s => s.EndsWith(suffix, StringComparison.Ordinal));
    }

    private sealed class Panel
    {
        private readonly int width, height;
        private readonly byte[] red;

        public Panel(Bitmap frame)
        {
            width = frame.Width;
            height = frame.Height;
            red = new byte[width * height];
            var data = frame.LockBits(new Rectangle(Point.Empty, frame.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var line = new byte[width * 4];
                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), line, 0, line.Length);
                    for (int x = 0; x < width; x++) red[y * width + x] = line[x * 4 + 2];
                }
            }
            finally { frame.UnlockBits(data); }
        }

        // A wide dark strip with a short bright title on the left, repeated
        // at the same horizontal coordinates. The title splits the strip on
        // some scanlines, so use the widest uninterrupted span for each bar.
        public Rectangle[] Headers()
        {
            var bars = new List<Rectangle>();
            for (int y = 1; y < height - 1; y++)
            for (int x = 0; x < width; )
            {
                while (x < width && red[y * width + x] > 23) x++;
                int start = x;
                while (x < width && red[y * width + x] <= 23) x++;
                int span = x - start;
                if (span < 290 || start == 0 || x == width) continue;
                int mid = start + span * 4 / 5;
                int top = y, bottom = y + 1, max = span / 22;
                while (top > 0 && y - top <= max && red[(top - 1) * width + mid] <= 23) top--;
                while (bottom < height && bottom - top <= max && red[bottom * width + mid] <= 23) bottom++;
                if (bottom - top > max || (bottom - top) * 40 < span) continue;
                int ink = 0;
                for (int j = top; j < bottom; j++)
                    for (int k = start; k < start + span / 9; k++)
                        if (red[j * width + k] > 110) ink++;
                if (ink < span * span / 7000) continue;
                var bar = Rectangle.FromLTRB(start, top, x, bottom);
                int match = bars.FindIndex(b => b.IntersectsWith(bar));
                if (match < 0) bars.Add(bar);
                else if (span > bars[match].Width) bars[match] = bar;
            }
            return bars.Select(a => bars.Where(b => Math.Abs(a.Left - b.Left) + Math.Abs(a.Right - b.Right)
                    <= a.Width / 60).OrderBy(b => b.Top).ToArray())
                .OrderByDescending(group => group.Length).FirstOrDefault() ?? new Rectangle[0];
        }

        // The next header may be offscreen. Check the twelve-slot grid
        // itself through the bottom of each row before counting anything.
        public bool HasGrid(int left, int top, double pitch)
        {
            int hits = 0;
            for (int i = 1; i < 12; i++)
            {
                int center = left + Round(i * pitch), margin = Round(pitch * .055);
                for (int x = center - margin; x <= center + margin; x++)
                {
                    int n = 0;
                    for (int j = 1; j <= 6; j++)
                    {
                        int p = (top + Round(j * pitch / 6.4)) * width + x;
                        if (red[p] >= 14 && red[p] <= 86 && Math.Min(red[p - margin], red[p + margin]) <= 17) n++;
                    }
                    if (n >= 5) { hits++; break; }
                }
            }
            return hits >= 6;
        }

        public bool Occupied(Rectangle cell)
        {
            int light = 0;
            for (int y = 2; y < 19; y++)
            for (int x = 2; x < 19; x++)
            {
                int p = (cell.Top + y * cell.Height / 20) * width + cell.Left + x * cell.Width / 20;
                if (red[p] >= 45 && ++light >= 8) return true;
            }
            return false;
        }
    }
}
