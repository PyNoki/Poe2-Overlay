using System;
using System.Drawing;
using System.Drawing.Imaging;

// A visible icon with unreadable digits can use the last known deadline.
// A missing icon gets a shorter grace period while the buff row rearranges.
internal sealed class SandCountdown
{
    private const int IconGrace = 1600, RefreshWindow = 500;
    private int last, candidate;
    private long changedAt, seenAt, candidateAt;

    internal void Clear() { last = candidate = 0; }

    // Rain of Blades is an icon alert first. Estimate the countdown only while the
    // icon is visible, and allow a label without digits until the first read.
    internal int ObserveVisible(int sample, long now)
    {
        if (sample == 0)
        {
            Clear();
            return 0;
        }
        int seconds = Observe(sample, now);
        if (seconds > 0) return seconds;
        return sample == SandTimer.Expired ? 0 : -1;
    }

    internal int Observe(int seconds, long now)
    {
        if (seconds == 0 && now - seenAt > IconGrace) Clear();
        if (seconds != 0) seenAt = now;
        int expected = last == 0 ? 0 : Math.Max(0, last - (int)((now - changedAt) / 1000));
        // A single bad digit can turn 0:08 into 0:00. Confirm an early zero
        // just like any other unexpected jump, but honour a normal expiry now.
        if (seconds == SandTimer.Expired)
        {
            if (expected <= 1 || (candidate == seconds && now - candidateAt <= RefreshWindow))
            {
                Clear();
                return 0;
            }
            candidate = seconds;
            candidateAt = now;
            return expected;
        }
        if (seconds > 0)
        {
            // A refresh can already have ticked down by the next good frame.
            bool confirmed = now - candidateAt <= RefreshWindow &&
                (seconds == candidate || seconds == candidate - 1);
            if (expected == 0 || seconds == last || seconds == expected || seconds == expected - 1 || confirmed)
            {
                if (seconds != last || now - changedAt >= 1000) changedAt = now;
                last = seconds;
                candidate = 0;
                return last;
            }
            candidate = seconds;
            candidateAt = now;
        }
        if (expected == 0) Clear();
        return expected;
    }
}

internal static class SandTimer
{
    // Distinguish a visible 0:00 from a missed icon (0) or unreadable plate (-1).
    internal const int Expired = -2;

    // The timer uses narrower strokes than a stack count. Each row describes a
    // digit as a 5 x 7 grid of average brightness, from 0 to 5. On a small
    // HUD the bowls of 0 and 6 can be as narrow as four pixels.
    private static readonly string[][] Digits =
    {
        new[] { "02320141423302443024330242413202320", "13420321424103441034410344203333231",
            "02344133232321233101332012431213333", "00221023441322424213242131332401221",
            "33431323422123310133211333123243320" }, // 0
        new[] { "01243234440014400144001440014400144", "11233233441003400034000340003400023",
            "33322333223333322222222222222222222" }, // 1
        new[] { "23320322420014200241014101321044443", "13320421441004400142013201331045444" }, // 2
        new[] { "23320221420024101342001440024223310", "23321320440024201343000350014433320",
            "12322333331123301233001340013412332" }, // 3
        new[] { "00130014400334023240344530124000230", "00241014410334113241344531134200241" }, // 4
        new[] { "14442330002333100243001440024223320", "14331241102322011342001530014213320",
            "01222013211232011233100240013301221" }, // 5
        new[] { "13442340005222052144510344304312320", "13321330114211041241401424104233231",
            "01221132112411023132330322323201210", "31111210002332001342102322123232321" }, // 6
        new[] { "24454111410014000420014000420014000", "24444112330014200231013100240003200" }, // 7
        new[] { "13441430332533114441410354202413421", "13431420343313313431331334203413431" }, // 8
        new[] { "13431431434303444244112440024234420", "13331320434203433134122341114323330" }  // 9
    };

    internal static int Read(BitmapData pixels, double scale, Point center)
    {
        if (center.IsEmpty) return 0;
        int seconds = ReadPlate(pixels, center, scale);
        return seconds == 0 ? Expired : seconds;
    }

    // Read only the m:ss plate directly below this icon, even if a neighbouring
    // buff has a brighter countdown. A covered or clipped timer is unknown (-1).
    internal static int ReadPlate(BitmapData pixels, Point center, double scale)
    {
        int radius = (int)Math.Round(20 * scale);
        int top = center.Y + (int)Math.Round(37 * scale);
        int bottom = center.Y + (int)Math.Round(57 * scale);
        if (top < 0 || bottom >= pixels.Height || center.X < radius || center.X + radius >= pixels.Width)
            return -1;

        var plate = InkBounds(pixels, center.X - radius, center.X + radius + 1, top, bottom + 1);
        int width = plate.Width;
        if (width < 25 * scale || width > 37 * scale || plate.Height < Math.Max(5, 8 * scale) ||
            plate.Height > 18 * scale) return -1;

        // The colon can touch the next digit on a small HUD. Split by the
        // measured line width, then trim each glyph independently.
        int colon = plate.Left + (int)Math.Round(width * .28);
        int tens = plate.Left + (int)Math.Round(width * .43);
        int ones = plate.Left + (int)Math.Round(width * .715);
        if (!HasColon(pixels, colon, tens, plate.Top, plate.Bottom)) return -1;
        int m = Digit(pixels, plate, plate.Left, colon);
        int t = Digit(pixels, plate, tens, ones);
        int u = Digit(pixels, plate, ones, plate.Right);
        return m < 0 || t < 0 || t > 5 || u < 0 ? -1 : m * 60 + t * 10 + u;
    }

    private const int Ink = 100;

    private static Rectangle InkBounds(BitmapData pixels, int left, int right, int top, int bottom)
    {
        int x0 = right, x1 = left, y0 = bottom, y1 = top;
        for (int y = top; y < bottom; y++)
        for (int x = left; x < right; x++)
        {
            if (InfusionReader.Green(pixels, x, y) < Ink) continue;
            x0 = Math.Min(x0, x);
            x1 = Math.Max(x1, x + 1);
            y0 = Math.Min(y0, y);
            y1 = Math.Max(y1, y + 1);
        }
        return x1 <= x0 ? Rectangle.Empty : Rectangle.FromLTRB(x0, y0, x1, y1);
    }

    private static bool HasColon(BitmapData pixels, int left, int right, int top, int bottom)
    {
        // The dots can be dimmer than the digits after scaling. Check the
        // brighter cores first since a lower threshold can join both dots.
        for (int threshold = 75; threshold >= 60; threshold -= 15)
        for (int x = left; x < right; x++)
        {
            int groups = 0;
            bool ink = false;
            for (int y = top; y < bottom; y++)
            {
                bool lit = InfusionReader.Green(pixels, x, y) >= threshold;
                if (lit && !ink) groups++;
                ink = lit;
            }
            if (groups == 2) return true;
        }
        return false;
    }

    private static int Digit(BitmapData pixels, Rectangle line, int left, int right)
    {
        var box = InkBounds(pixels, left, right, line.Top, line.Bottom);
        if (box.Width < 2 || box.Height < line.Height * .62) return -1;
        var ink = InfusionReader.DigitInk(pixels, box.Left, box.Top, box.Width, box.Height);
        int result = -1;
        double best = .5;
        for (int d = 0; d < Digits.Length; d++)
        for (int variant = 0; variant < Digits[d].Length; variant++)
        {
            // Resampling can turn a 3 into a 1. Only compare the extra
            // compact glyphs at the stroke widths where they occur.
            if (variant >= 2 && !UseExtraGlyph(d, box)) break;
            double score = Similarity(ink, Digits[d][variant]);
            if (score > best)
            {
                result = d;
                best = score;
            }
        }
        return result;
    }

    private static bool UseExtraGlyph(int digit, Rectangle box)
    {
        switch (digit)
        {
            case 1: return box.Height <= 8 && box.Width == 2;
            case 3: return box.Height <= 8 && box.Width >= 4;
            case 5: return true;
            case 6: return box.Height <= 11;
            default: return box.Height <= 8;
        }
    }

    // Normalized correlation tolerates changes in contrast as the HUD scales.
    private static double Similarity(int[] ink, string pattern)
    {
        int a = 0, b = 0, aa = 0, bb = 0, ab = 0, n = ink.Length;
        for (int i = 0; i < n; i++)
        {
            int x = ink[i], y = pattern[i] - '0';
            a += x;
            b += y;
            aa += x * x;
            bb += y * y;
            ab += x * y;
        }
        double variance = n * aa - a * a;
        if (variance < n * n * 12 * 12) return 0;
        return (n * ab - a * b) / Math.Sqrt(variance * (n * bb - b * b));
    }
}
