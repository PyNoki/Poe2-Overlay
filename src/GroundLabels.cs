using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Find the horizontal rules above and below dropped-item captions. Rules can
// be a gradient, a solid line, or shared with the next caption in a pile.
internal static class GroundLabels
{
    public static Rectangle[] Find(Bitmap frame, bool includeMidtones = false)
    {
        if (frame == null)
            throw new ArgumentNullException("frame");
        if (frame.Width < 40 || frame.Height < 18)
            return new Rectangle[0];
        return new Detector(frame).Find(includeMidtones);
    }

    private sealed class Detector
    {
        private readonly int width, height;
        private readonly byte[] light;

        public Detector(Bitmap frame)
        {
            width = frame.Width;
            height = frame.Height;
            light = new byte[width * height];
            var bits = frame.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                var row = new byte[width * 3];
                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), row, 0, row.Length);
                    for (int x = 0, pos = y * width; x < row.Length; x += 3)
                        light[pos++] = Math.Max(row[x], Math.Max(row[x+1], row[x+2]));
                }
            }
            finally { frame.UnlockBits(bits); }
        }

        private sealed class Match
        {
            public Rectangle Box;
            public double Score;
        }

        public Rectangle[] Find(bool includeMidtones)
        {
            int minHeight = Math.Max(14, height / 60);
            int maxHeight = Math.Min(height, Math.Max(100, height / 18));
            var matches = new List<Match>();
            Collect(matches, minHeight, maxHeight);
            // High-visibility filters can use black type on solid bright fills.
            for (int i = 0; i < light.Length; i++)
                light[i] = (byte)(255 - light[i]);
            Collect(matches, minHeight, maxHeight);
            if (includeMidtones)
            {
                // Black type on a medium fill (e.g. purple) still has bright
                // margins after inversion. Stretch just the dark half of the
                // original range, retaining the same stroke and margin tests.
                for (int i = 0; i < light.Length; i++)
                    light[i] = (byte)Math.Max(0, 2 * light[i] - 255);
                Collect(matches, minHeight, maxHeight);
            }
            return Deduplicate(matches);
        }

        private void Collect(List<Match> matches, int minHeight, int maxHeight)
        {
            var tops = new List<Rectangle>();
            var bottoms = new List<Rectangle>();
            FindLines(tops, 2, 0, height - minHeight + 1);
            FindLines(bottoms, -2, minHeight - 1, height);

            int first = 0;
            foreach (Rectangle bottom in bottoms)
            {
                while (first < tops.Count && bottom.Y - tops[first].Y >= maxHeight)
                    first++;
                for (int i = first; i < tops.Count; i++)
                {
                    Rectangle top = tops[i];
                    int h = bottom.Y - top.Y + 1;
                    if (h < minHeight)
                        break;
                    int x = Math.Max(top.X, bottom.X), end = Math.Min(top.Right, bottom.Right);
                    if (end - x < h * 1.6 || end - x > h * 20 ||
                        (end - x) * 3 < Math.Max(top.Width, bottom.Width))
                        continue;
                    double score = Grade(x, end, top.Y, h);
                    if (score <= 0)
                        continue;
                    int leftGuess = Math.Abs(top.Left - bottom.Left) > h * .80 ? x : Math.Min(top.Left, bottom.Left);
                    int rightGuess = (Math.Abs(top.Right - bottom.Right) > h * .80 ? end : Math.Max(top.Right, bottom.Right)) - 1;
                    int left = Side(leftGuess, top.Y, h, 1), right = Side(rightGuess, top.Y, h, -1);
                    // The narrow indicators under buffs are also bordered text.
                    if (right - left < h * 1.5 || (right - left < 3 * h && top.Y < height / 10 && left < width / 3))
                        continue;
                    // Prefer aligned pairs covering the whole line of text over
                    // fragments from an adjacent or partially obscured caption.
                    score += 620.0 * (end - x) / (top.Width + bottom.Width);
                    score += ((right - left) * 12.0 + (end - x) * 9.0) / h;
                    score -= 45.0 * (Math.Max(0, left - x) + Math.Max(0, end - right - 1)) / h;
                    matches.Add(new Match
                    {
                        Box = Rectangle.FromLTRB(left, top.Y, right + 1, bottom.Bottom),
                        Score = score
                    });
                }
            }
        }

        private static Rectangle[] Deduplicate(List<Match> matches)
        {
            matches.Sort(delegate(Match a, Match b) { return b.Score.CompareTo(a.Score); });
            var labels = new List<Rectangle>();
            foreach (Match hit in matches)
            {
                bool duplicate = false;
                foreach (var box in labels)
                {
                    Rectangle overlap = Rectangle.Intersect(hit.Box, box);
                    if (overlap.Height > Math.Min(box.Height, hit.Box.Height) / 2 &&
                        overlap.Width > Math.Min(box.Width, hit.Box.Width) / 2)
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (!duplicate)
                    labels.Add(hit.Box);
            }
            labels.Sort(delegate(Rectangle a, Rectangle b) { return a.Top == b.Top ? a.Left.CompareTo(b.Left) : a.Top.CompareTo(b.Top); });
            return labels.ToArray();
        }

        private void FindLines(List<Rectangle> lines, int step, int start, int end)
        {
            int delta = step * width;
            for (int y = start; y < end; y++)
            {
                int left = -1, last = -1;
                for (int x = 0, p = y * width; x < width; x++, p++)
                {
                    int inside = light[p + delta];
                    if (inside < 105 && light[p] - inside >= 14)
                    {
                        if (left < 0)
                            left = x;
                        last = x;
                    }
                    else if (left >= 0 && x - last > 2)
                    {
                        if (last - left >= 29)
                            lines.Add(new Rectangle(left, y, last - left + 1, 1));
                        left = -1;
                    }
                }
                if (left >= 0 && last - left >= 29)
                    lines.Add(new Rectangle(left, y, last - left + 1, 1));
            }
        }

        // A caption contains one row of lettering between quiet margins.
        private double Grade(int x, int end, int top, int h)
        {
            int margin = 0, text = 0, strokes = 0, lines = 0;
            int n = end - x;
            int letters = 0;
            for (int xx = x; xx < end; xx++)
            {
                for (int y = h / 4; y < h * 3 / 4; y++)
                    if (light[(top + y) * width + xx] > 88)
                    {
                        ++letters;
                        break;
                    }
            }
            if (letters < n * .48)
                return 0;
            for (int y = 0; y < h; y++)
            {
                bool padding = y >= h / 10 && y < h / 5 || y >= h * 4 / 5 && y < h - h / 10;
                bool center = y >= h * 3 / 10 && y < h * 7 / 10;
                if (!padding && !center && y > 0 && y < h - 1)
                    continue;
                for (int p = (top + y) * width + x, limit = p + n; p < limit; p++)
                {
                    int value = light[p];
                    if (padding)
                    {
                        if (value > 90 || Math.Abs(value - light[p+1]) > 17) margin++;
                    }
                    else if (center)
                    {
                        if (value > 92) text++;
                        if (Math.Abs(value - light[p+1]) > 35) strokes++;
                    }
                    else
                        lines += value;
                }
            }
            if (margin > n * h * .020 || text < n * h * .038 || text > n * h * .24 || strokes < n * 1.03)
                return 0;
            return (lines + 20 * strokes - margin * 50) / (double)n;
        }

        // Faded rules can be shorter than the actual label. Look for a
        // vertical step continuing through both margins, or a solid border.
        private int Side(int guess, int top, int h, int direction)
        {
            int result = guess, best = 0;
            int first = Math.Max(1, guess - h);
            int last = Math.Min(width - 2, guess + h);
            for (int x = first; x <= last; x++)
            {
                int score = -Math.Abs(x - guess) * 10;
                int border = 0, sides = 0;
                for (int y = h/10; y < h - h/10; y++)
                {
                    int p = (top + y) * width + x;
                    int diff = light[p - direction] - light[p];
                    if (diff > 60) border++;
                    int weight = y < h / 4 || y >= h * 3 / 4 ? 2 : 1;
                    if (weight == 2 && Math.Abs(diff) > 4) sides++;
                    score += Math.Min(44, Math.Abs(diff)) * weight;
                    if (light[p] > 94) score -= 80;
                }
                if (border > h * .62)
                    score += h * 20;
                else if (Math.Abs(x - guess) > h * .70)
                    continue;
                if (sides >= h * .085 && score > best)
                {
                    best = score;
                    result = border > h * .64 ? x - direction : x;
                }
            }
            return result;
        }
    }
}
