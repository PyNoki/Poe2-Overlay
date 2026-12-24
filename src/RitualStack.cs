using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal static class RitualStack
{
    // Normalized 7 x 9 ink coverage, sampled from the game's stack counts
    // and HUD numerals. The narrower and wider variants use the same scale.
    private static readonly string[][] Shapes =
    {
        new[] { "012541004748712830395482027768202774820277293028316846610156210",
                "048894027326836600285850006785000678600066671028328626610266310" },
        new[] { "123677556789871125887001588700158870015887001588700158870015887" },
        new[] { "135421067468405403881000387100048300027400027510037642227988884",
                "687885185128920001694000188200038510038500027600038422229988897" },
        new[] { "235633078228842200695001586100348840000399000039811238836676320" },
        new[] { "000043000059400056840036284017318405865875344496300019400001730",
                "000261000179100175910055391037159107526923777897400059100005910" },
        new[] { "577777678222217722000676774100038950000798010079712269606776310",
                "098888539333205922210244786200017970000598000069622368704676210" },
        new[] { "025777218622217820000985665197336959600387872038648626610246410",
                "015888516821123840000596675168213866820078494007717713820257520" },
        new[] { "488888602446830000760000383000176000038200017500005820002850000" },
        new[] { "158783038314723940460179672003898302723882660039677003842876851" },
        new[] { "047773037537726820585783048658636861466685000168322248513778620",
                "147785048104837800286781008738754970243494000058234358401475300" }
    };

    // Only for stackables. A missing or ambiguous number must never imply one.
    public static int Read(Bitmap capture, Rectangle cell, bool scaledStorage = false)
    {
        if (capture == null || cell.Width < 32 || cell.Height < 32 ||
            !new Rectangle(0, 0, capture.Width, capture.Height).Contains(cell))
            return 0;
        double scale = Math.Min(cell.Width, cell.Height) / 66.0;
        int width = (int)Math.Ceiling(54 * scale), height = (int)Math.Ceiling(27 * scale);
        var gray = new int[width, height];
        var area = new Rectangle(cell.X, cell.Y, width, height);
        var bits = capture.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var row = new byte[3 * width];
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), row, 0, row.Length);
                for (int x = 0, i = 0; x < width; x++, i += 3)
                {
                    int low = Math.Min(row[i], Math.Min(row[i+1], row[i+2]));
                    int high = Math.Max(row[i], Math.Max(row[i+1], row[i+2]));
                    if (high - low <= (scaledStorage ? 24 : scale < .85 ? 16 : 12))
                        gray[x, y] = low;
                }
            }
        }
        finally { capture.UnlockBits(bits); }

        // Some counts are dimmed to roughly half the usual brightness.
        int answer = 0;
        foreach (int threshold in new[] { 52, 74, 108, 155 })
        {
            int value = ReadAt(gray, scale, threshold, scaledStorage);
            if (value <= 0)
                continue;
            if (answer != 0 && value != answer)
                return 0;
            answer = value;
        }
        return answer;
    }

    private static int ReadAt(int[,] gray, double scale, int threshold, bool scaledStorage)
    {
        int width = gray.GetLength(0), height = gray.GetLength(1);
        var seen = new bool[width, height];
        var queue = new Queue<Point>();
        int count = 0, previous = 0, peak = 0;
        for (int x = 0; x < width; ++x)
        {
            if ((count == 0 && x > 11 * scale) || (count != 0 && x - previous > 7 * scale + 1))
                break;
            for (int y = 0; y < height; ++y)
            {
                if (seen[x, y] || gray[x, y] < threshold)
                    continue;
                int top = y, bottom = y, right = x, maximum = 0;
                queue.Enqueue(new Point(x, y));
                seen[x, y] = true;
                while (queue.Count != 0)
                {
                    Point p = queue.Dequeue();
                    maximum = Math.Max(maximum, gray[p.X, p.Y]);
                    right = Math.Max(right, p.X);
                    top = Math.Min(top, p.Y);
                    bottom = Math.Max(bottom, p.Y);
                    for (int j = Math.Max(0, p.Y-1); j <= Math.Min(height-1, p.Y+1); j++)
                    for (int i = Math.Max(0, p.X-1); i <= Math.Min(width-1, p.X+1); i++)
                    {
                        if (gray[i, j] < threshold || seen[i, j])
                            continue;
                        seen[i, j] = true;
                        queue.Enqueue(new Point(i, j));
                    }
                }
                if (top < 3 * scale || top > 11 * scale || bottom < 15 * scale || bottom > 24 * scale ||
                    x < 3 * scale || bottom-top+1 < 9 * scale || maximum < 95)
                    continue;
                int digit = Classify(gray, Rectangle.FromLTRB(x, top, right + 1, bottom + 1), maximum);
                if (maximum < peak * .7 || digit < 0 || (count == 0 && digit == 0) || count >= 1000)
                    return 0;
                count = count * 10 + digit;
                previous = right + 1;
                peak = maximum;
            }
        }
        // A small, faint second digit may fragment into disconnected strokes.
        // Reject a partial count if there is still a column of bright text.
        if (count != 0 && (scale < .96 || scaledStorage))
        {
            int occupied = 0;
            for (int y = (int)(6 * scale); y < 21 * scale; ++y)
            {
                for (int x = previous; x < Math.Min(width, previous + 13 * scale); ++x)
                {
                    if (gray[x, y] < peak * .68)
                        continue;
                    occupied++;
                    break;
                }
            }
            if (occupied >= 8 * scale)
                return 0;
        }
        return count;
    }

    private static double ShapeError(double[] ink, string sample)
    {
        double total = 0;
        for (int i = 0; i < ink.Length; ++i)
        {
            double diff = ink[i] - (sample[i] - '0');
            total += diff * diff;
        }
        return total;
    }

    private static int Classify(int[,] gray, Rectangle r, int peak)
    {
        if (r.Width < r.Height * .22 || r.Width > r.Height * .95)
            return -1;
        var ink = new double[63];
        for (int y = 0; y < r.Height * 9; y++)
        for (int x = 0; x < r.Width * 7; x++)
            ink[(y / r.Height) * 7 + x / r.Width] += gray[r.Left + x / 7, r.Top + y / 9];
        for (int i = 0; i < ink.Length; ++i)
            ink[i] = Math.Min(9, ink[i] * 9 / (r.Width * r.Height * peak));
        int digit = -1;
        double best = double.MaxValue, second = best;
        for (int d = 0; d < Shapes.Length; ++d)
        {
            double error = double.MaxValue;
            foreach (string sample in Shapes[d])
                error = Math.Min(error, ShapeError(ink, sample));
            if (error < best)
            {
                second = best;
                best = error;
                digit = d;
            }
            else if (error < second)
                second = error;
        }
        // At 720p the 1 may be just two pixels across. Its short shoulder
        // and bright right stem must both survive before accepting that glyph.
        if (digit == 1 && best > 260 && r.Width == 2 && r.Height == 6 && peak >= 170)
        {
            const string narrowOne = "888899966689995557999333699933369993336999333699933369994446999";
            double error = ShapeError(ink, narrowOne);
            if (error <= 35) best = error;
        }
        if (digit == 1 && (r.Width > r.Height * .6 || best > 260))
            return -1;
        return best < 350 && second > best * 1.25 ? digit : -1;
    }
}
