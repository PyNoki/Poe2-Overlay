using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal static class VendorMatchDetector
{
    private const int VendorColumns = 12;

    // The supplied rectangle describes the complete grid, even if the screenshot clips its last rows.
    internal static Rectangle[] FindInGrid(Bitmap frame, Rectangle grid, int gridRows, int bottomLimit)
    {
        if (frame == null)
            throw new ArgumentNullException("frame");
        if (gridRows <= 0)
            throw new ArgumentOutOfRangeException("gridRows");

        double cellWidth = (double)grid.Width / VendorColumns;
        double cellHeight = (double)grid.Height / gridRows;
        if (cellWidth < 12 || cellHeight < 12)
            return new Rectangle[0];

        // OCR's heading-derived scale is approximate. Look around the estimated grid,
        // then measure the actual item borders rather than snapping output to that estimate.
        int sideMargin = (int)Math.Ceiling(cellWidth * 0.65);
        int topMargin = (int)Math.Ceiling(cellHeight * 1.15);
        var area = Rectangle.FromLTRB(grid.Left - sideMargin, grid.Top - topMargin,
            grid.Right + sideMargin, Math.Min(bottomLimit, grid.Bottom + (int)Math.Ceiling(cellHeight * 0.30)));
        area.Intersect(new Rectangle(Point.Empty, frame.Size));
        if (area.Width <= 0 || area.Height <= 0)
            return new Rectangle[0];

        var pixels = new BorderPixels(frame, area);
        var vertical = pixels.FindLines(false, cellHeight);
        var horizontal = pixels.FindLines(true, cellWidth);
        // Even neighboring matches only produce a narrow band at each grid line.
        // Refuse an ambiguous frame before combining unrelated bright lines.
        if (vertical.Count > LineLimit(VendorColumns, cellWidth) ||
            horizontal.Count > LineLimit(gridRows, cellHeight))
            return new Rectangle[0];
        var columns = FindSpans(vertical, cellWidth, 2);
        var rows = FindSpans(horizontal, cellHeight, 4);
        var matches = new List<Match>();

        foreach (Span x in columns)
        {
            foreach (Span y in rows)
            {
                double left = pixels.Coverage(false, x.Start, y, cellHeight);
                double right = pixels.Coverage(false, x.End, y, cellHeight);
                if (left < 0.58 || right < 0.58)
                    continue;

                double top = pixels.Coverage(true, y.Start, x, cellWidth);
                double bottom = pixels.Coverage(true, y.End, x, cellWidth);
                double score = left + right + top + bottom;
                if (top < 0.58 || bottom < 0.58 || score < 2.96)
                    continue;

                // Two adjacent highlighted items can form a larger lit outline.
                // A complete gold divider inside that outline still belongs to two items.
                if (pixels.HasDivider(false, vertical, x, y, cellWidth, cellHeight) ||
                    pixels.HasDivider(true, horizontal, y, x, cellHeight, cellWidth))
                    continue;

                var bounds = Rectangle.FromLTRB(area.Left + x.Start, area.Top + y.Start,
                    area.Left + x.End + 1, area.Top + y.End + 1);
                matches.Add(new Match(bounds, score));
            }
        }

        matches.Sort((first, second) => second.Score.CompareTo(first.Score));
        var accepted = new List<Rectangle>();
        foreach (Match match in matches)
        {
            // Alternate edge pixels can describe the same item at a thick/shared border.
            // Shrinking for the overlap test also allows neighboring items to share a line.
            Rectangle inside = Rectangle.Inflate(match.Bounds, -2, -2);
            if (!accepted.Exists(item => Rectangle.Inflate(item, -2, -2).IntersectsWith(inside)))
                accepted.Add(match.Bounds);
        }

        accepted.Sort((first, second) => first.Top != second.Top
            ? first.Top.CompareTo(second.Top) : first.Left.CompareTo(second.Left));
        return accepted.ToArray();
    }

    private static int LineLimit(int cells, double pitch)
    {
        return (cells + 1) * Math.Max(6, (int)Math.Ceiling(pitch * 0.12));
    }

    private static List<Span> FindSpans(List<int> lines, double pitch, int maxCells)
    {
        var spans = new List<Span>();
        for (int i = 0; i < lines.Count; i++)
        {
            for (int j = i + 1; j < lines.Count; j++)
            {
                int length = lines[j] - lines[i] + 1;
                if (length > pitch * maxCells * 1.14)
                    break;

                int cells = (int)Math.Round(length / pitch);
                double size = cells * pitch;
                if (cells >= 1 && cells <= maxCells && Math.Abs(length - size) <= Math.Max(3, size * 0.12))
                    spans.Add(new Span(lines[i], lines[j], cells));
            }
        }
        return spans;
    }

    private struct Span
    {
        internal readonly int Start;
        internal readonly int End;
        internal readonly int Cells;

        internal Span(int start, int end, int cells)
        {
            Start = start;
            End = end;
            Cells = cells;
        }
    }

    private struct Match
    {
        internal readonly Rectangle Bounds;
        internal readonly double Score;

        internal Match(Rectangle bounds, double score)
        {
            Bounds = bounds;
            Score = score;
        }
    }

    private sealed class BorderPixels
    {
        private readonly int width;
        private readonly int height;
        private readonly bool[] gold;

        internal BorderPixels(Bitmap frame, Rectangle area)
        {
            width = area.Width;
            height = area.Height;
            gold = new bool[width * height];
            PixelFormat format = frame.PixelFormat;
            if (format == PixelFormat.Format24bppRgb || format == PixelFormat.Format32bppArgb ||
                format == PixelFormat.Format32bppRgb || format == PixelFormat.Format32bppPArgb)
            {
                Read(frame, area, format);
                return;
            }

            using (var copy = frame.Clone(area, PixelFormat.Format24bppRgb))
                Read(copy, new Rectangle(Point.Empty, copy.Size), PixelFormat.Format24bppRgb);
        }

        private void Read(Bitmap frame, Rectangle area, PixelFormat format)
        {
            int pixelSize = Image.GetPixelFormatSize(format) / 8;
            var row = new byte[width * pixelSize];
            BitmapData data = frame.LockBits(area, ImageLockMode.ReadOnly, format);
            try
            {
                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                    for (int x = 0; x < width; x++)
                    {
                        int offset = x * pixelSize;
                        gold[y * width + x] = IsMatchGold(row[offset + 2], row[offset + 1], row[offset]);
                    }
                }
            }
            finally
            {
                frame.UnlockBits(data);
            }
        }

        private static bool IsMatchGold(int red, int green, int blue)
        {
            // A native highlight is light gold (#E7B477 in the reference); the
            // bronze parts of the unhighlighted item grid are much darker.
            return red >= 200 && green >= 149 && green <= 212 && blue >= 91 && blue <= 150 &&
                red - green >= 26 && green - blue >= 28;
        }

        private bool At(bool horizontal, int line, int position)
        {
            return gold[horizontal ? line * width + position : position * width + line];
        }

        internal List<int> FindLines(bool horizontal, double pitch)
        {
            int limit = horizontal ? height : width;
            int length = horizontal ? width : height;
            int minimum = Math.Max(7, (int)Math.Round(pitch * 0.35));
            int maxGap = Math.Max(1, (int)Math.Round(pitch * 0.06));
            var result = new List<int>();
            for (int line = 0; line < limit; line++)
            {
                int hits = 0;
                int misses = 0;
                for (int position = 0; position < length; position++)
                {
                    if (At(horizontal, line, position))
                    {
                        misses = 0;
                        if (++hits >= minimum)
                        {
                            result.Add(line);
                            break;
                        }
                    }
                    else if (++misses > maxGap)
                    {
                        hits = 0;
                    }
                }
            }
            return result;
        }

        internal double Coverage(bool horizontal, int line, Span span, double pitch)
        {
            int inset = Math.Max(2, (int)Math.Round(pitch * 0.12));
            int start = span.Start + inset;
            int end = span.End - inset;
            int count = 0;
            for (int position = start; position <= end; position++)
            {
                if (At(horizontal, line, position))
                    count++;
            }
            return (double)count / (end - start + 1);
        }

        internal bool HasDivider(bool horizontal, List<int> lines, Span between, Span edge,
            double dividerPitch, double edgePitch)
        {
            if (between.Cells < 2)
                return false;

            double minimum = between.Start + dividerPitch * 0.74;
            double maximum = between.End - dividerPitch * 0.74;
            return lines.Exists(line => line >= minimum && line <= maximum &&
                Coverage(horizontal, line, edge, edgePitch) >= 0.70);
        }
    }
}
