using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal struct InfusionStacks : IEquatable<InfusionStacks>
{
    public static readonly InfusionStacks Empty = new InfusionStacks();
    public readonly int Ice, Lightning, Fire, Frenzy, Rage, Glory;
    internal readonly int SandSample;
    public int SandSeconds { get { return SandSample == SandTimer.Expired ? 0 : SandSample; } }

    public InfusionStacks(int ice, int lightning, int fire, int frenzy = 0, int rage = 0, int glory = 0,
        int sandSeconds = 0)
    {
        Ice = ice;
        Lightning = lightning;
        Fire = fire;
        Frenzy = frenzy;
        Rage = rage;
        Glory = glory;
        SandSample = sandSeconds;
    }

    public bool HasActiveBuff(InfusionSettings settings)
    {
        return Ice > 0 || Lightning > 0 || Fire > 0 || (settings.TrackFrenzy && Frenzy > 0) ||
            (settings.TrackRage && Rage > 0) || (settings.TrackGlory && Glory > 0) ||
            (settings.TrackSand && SandSeconds > 0);
    }

    public bool Equals(InfusionStacks other)
    {
        return Ice == other.Ice && Lightning == other.Lightning && Fire == other.Fire &&
            Frenzy == other.Frenzy && Rage == other.Rage && Glory == other.Glory && SandSeconds == other.SandSeconds;
    }

    public override bool Equals(object obj)
    {
        return obj is InfusionStacks && Equals((InfusionStacks)obj);
    }

    public override int GetHashCode()
    {
        return (((((Ice * 31 + Lightning) * 31 + Fire) * 31 + Frenzy) * 31 + Rage) * 31 + Glory) * 31 + SandSeconds;
    }

    public static bool operator ==(InfusionStacks a, InfusionStacks b) { return a.Equals(b); }
    public static bool operator !=(InfusionStacks a, InfusionStacks b) { return !a.Equals(b); }

    public override string ToString()
    {
        return String.Format("Ice {0}, Lightning {1}, Fire {2}, Frenzy {3}, Rage {4}, Glory {5}, Sand {6}s",
            Ice, Lightning, Fire, Frenzy, Rage, Glory, SandSeconds);
    }
}

internal static class InfusionReader
{
    // Offsets from each buff's center at a 1360 px client height, followed by RGB.
    // Check several highlights and the surrounding shadows. The blue skill buffs
    // can have almost the same palette as Lightning, but different artwork.
    private static readonly int[,] Cold =
    {
        { 15, -9, 242, 252, 255 }, {  0,   6, 254, 254, 255 }, { -18,   5,  28,  28,  34 },
        {-10, -9, 211, 216, 227 }, { 16,  13,  62,  71,  81 }, { -18, -18,  50,  57,  71 },
        { 10, -3, 188, 196, 211 }, { -5,  15, 183, 188, 200 }, {   0,  -8,  77,  86, 100 },
        {-10,  1,  45,  50,  62 }, { 21, -18, 205, 225, 245 }, { -20,  -4,  31,  34,  38 }
    };

    private static readonly int[,] Lightning =
    {
        { -8, 10, 187, 240, 255 }, { 15, -11,  13,  27, 159 }, {  12,   5, 181, 209, 255 },
        {-17,-18,   8,   8,  45 }, { -3, -11, 116, 140, 247 }, {   6,  -5,  33,  49, 190 },
        { 16, 14,  31,  41, 174 }, { -7,  15, 146, 181, 255 }, {   1,   8,  71, 113, 249 },
        {-19, 10, 151, 205, 255 }, {-19,  -7,  26,  33, 122 }, {   7, -19,   8,  13,  82 }
    };

    // Fire has three bright embers and a dark upper-left corner. A common
    // orange skill buff instead has its brightest flame in that corner.
    private static readonly int[,] Fire =
    {
        { -6,  9, 255, 255, 237 }, {-18, -17,  45,  18,   8 }, {  11,  -7, 255, 255, 234 },
        { 19, 14,  67,  17,   6 }, { -9,  -9, 252, 238, 195 }, { -20,   5, 163,  53,  21 },
        {  7,-18,  71,  37,  16 }, { 15,   6, 100,  40,  16 }, {   0,  -1, 230,  96,  35 },
        {-14, -4, 145,  65,  28 }, {-21,  16, 184,  51,  15 }, {   6,  13, 152,  55,  25 }
    };

    // Frenzy Charges have a dark core and two yellow highlights on opposite
    // sides of a green ring. Check the full pattern, not just the HUD colour.
    private static readonly int[,] Frenzy =
    {
        { -13,  2, 255, 255,  0 }, {   0,   0,  24,  24, 10 }, { 12, -8, 250, 253,  7 },
        { -19,-17,  24,  50,  5 }, { -10,   8, 248, 255,  3 }, {  0,-17,  72, 160,  0 },
        {  14, -3, 237, 250,  2 }, {   5,   1,  22,  22,  8 }, {-16, -5,  81, 188,  0 },
        {  20, 17,  24,  44,  8 }, {   4,  15,  56, 160,  0 }, { 18, -6,  50, 123,  0 },
        { -11, 13,  42, 122,  0 }, {  -6,   8, 215, 225,  0 }
    };

    // Scaling softens the two yellow highlights. Keep native matches first
    // so the counter stays aligned with the original icon centre.
    private static readonly int[,] ScaledFrenzy = ScaledFrenzySignature();

    private static int[,] ScaledFrenzySignature()
    {
        var pattern = (int[,])Frenzy.Clone();
        pattern[0, 2] = 218; pattern[0, 3] = 235; pattern[0, 4] = 20;
        pattern[2, 2] = 214; pattern[2, 3] = 223; pattern[2, 4] = 23;
        return pattern;
    }

    // Icon centres in a 1360px client. Allow for extra top padding and the
    // shift when a buff includes both a stack and a timer.
    private const int FirstRowBottom = 80, SecondRowTop = 106, SecondRowBottom = 180;

    public static Size StripSize(Size client, bool trackSand = true)
    {
        int height = SecondRowBottom + (trackSand ? 60 : 44);
        return new Size(client.Width, (int)Math.Ceiling(client.Height * height / 1360.0));
    }

    // A missing icon is zero. An unreadable plate
    // returns -1 so the caller can handle it separately from a spent stack.
    public static InfusionStacks Read(Bitmap strip, int clientHeight, bool trackFrenzy = true, bool trackSand = true)
    {
        double scale = clientHeight / 1360.0;
        if (clientHeight < 480 || strip.Height < 92 * scale || strip.Width < 76 * scale)
            return InfusionStacks.Empty;

        var bounds = new Rectangle(0, 0, strip.Width, strip.Height);
        BitmapData pixels = strip.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            return new InfusionStacks(Find(pixels, scale, Cold), Find(pixels, scale, Lightning),
                Find(pixels, scale, Fire), trackFrenzy ? Find(pixels, scale, Frenzy) : 0,
                sandSeconds: trackSand ? SandTimer.Read(pixels, scale) : 0);
        }
        finally { strip.UnlockBits(pixels); }
    }

    private static int Find(BitmapData pixels, double scale, int[,] signature)
    {
        Point center = FindIcon(pixels, scale, signature);
        if (center.IsEmpty && signature == Frenzy)
            center = FindIcon(pixels, scale, ScaledFrenzy);
        if (center.IsEmpty) return 0;
        if (center.Y + (int)(41 * scale) >= pixels.Height) return -1;
        return ReadCount(pixels, center, scale);
    }

    internal static Point FindIcon(BitmapData pixels, double scale, int[,] signature)
    {
        // Scan across the row because collecting or spending a buff changes slot order.
        int count = signature.GetLength(0);
        var offsets = new int[count];
        for (int i = 0; i < count; i++)
            offsets[i] = (int)Math.Round(signature[i, 0] * scale) * 3 +
                (int)Math.Round(signature[i, 1] * scale) * pixels.Stride;

        // Require an average channel error under 24, then keep the closest match.
        int limit = count * 3 * 24;
        Point center = Point.Empty;
        int margin = (int)Math.Ceiling(24 * scale);
        int firstEnd = (int)(FirstRowBottom * scale), secondStart = (int)(SecondRowTop * scale);
        int last = Math.Min((int)(SecondRowBottom * scale), pixels.Height - margin - 1);
        for (int y = (int)(40 * scale); y <= last; y++)
        {
            if (y > firstEnd && y < secondStart) continue;
            int start = y * pixels.Stride + margin * 3;
            for (int x = margin; x < pixels.Width - margin; x++, start += 3)
            {
                // Each signature starts on a bright highlight.
                if (Marshal.ReadByte(pixels.Scan0, start + offsets[0] + 1) < 145)
                    continue;
                int error = 0;
                for (int i = 0; i < count && error < limit; i++)
                {
                    int p = start + offsets[i];
                    error += Math.Abs(Marshal.ReadByte(pixels.Scan0, p + 2) - signature[i, 2]) +
                        Math.Abs(Marshal.ReadByte(pixels.Scan0, p + 1) - signature[i, 3]) +
                        Math.Abs(Marshal.ReadByte(pixels.Scan0, p) - signature[i, 4]);
                }
                if (error < limit)
                {
                    limit = error;
                    center = new Point(x, y);
                }
            }
        }
        return center;
    }

    internal static int Green(BitmapData pixels, int x, int y)
    {
        return Marshal.ReadByte(pixels.Scan0, y * pixels.Stride + x * 3 + 1);
    }

    private static int ReadCount(BitmapData pixels, Point center, double scale)
    {
        // Infusions at one stack have a silver lower rim. A charge may instead
        // have an explicit 1 on a dark plate, even with time remaining below it.
        int side = (int)Math.Round(15 * scale);
        for (int y = center.Y + (int)(25 * scale); y <= center.Y + 32 * scale; y++)
        {
            if (Green(pixels, center.X - side, y) > 72 && Green(pixels, center.X + side, y) > 72 &&
                Green(pixels, center.X, y + (int)Math.Round(5 * scale)) < 80)
                return 1;
        }

        // The timer is a separate row. Bound just the white count above it.
        int radius = (int)Math.Ceiling(9 * scale);
        int left = pixels.Width, right = 0, top = pixels.Height, bottom = 0;
        for (int y = center.Y + (int)(24 * scale); y <= center.Y + 41 * scale; y++)
        {
            for (int x = center.X - radius; x <= center.X + radius; x++)
            {
                if (Green(pixels, x, y) < 75)
                    continue;
                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x);
                bottom = Math.Max(bottom, y);
            }
        }
        int width = right - left + 1, height = bottom - top + 1;
        if (width < 2 * scale || width > 13 * scale || height < Math.Max(4, 7 * scale) || height > 17 * scale)
            return -1;
        if (width <= 6 * scale && width * 2 <= height + 1)
        {
            // A 1 has a continuous stem on its right and a short flag near the top.
            for (int x = left + width / 2; x <= right; x++)
            {
                int y = top + 1;
                while (y <= bottom && Green(pixels, x, y) >= 75) y++;
                if (y > bottom && Green(pixels, left, top + height / 2) < 75)
                    return 1;
            }
            return -1;
        }
        if (width < 4 * scale) return -1;
        return Classify(pixels, left, top, width, height);
    }

    // Five columns by seven rows of ink density, 0 = black to 5 = white.
    // Only the numeric counter needs to be read, so no general OCR is required.
    private static readonly string[] Digits =
    {
        "24321" + "32242" + "10242" + "00230" + "01410" + "23211" + "34433", // 2
        "24431" + "22142" + "01331" + "01342" + "00144" + "01243" + "23310", // 3
        "00130" + "01340" + "02340" + "23141" + "33343" + "11241" + "00140", // 4
        "24443" + "33110" + "23331" + "00144" + "00145" + "01242" + "23320", // 5
        "13432" + "33110" + "53221" + "52243" + "51034" + "43132" + "13320", // 6
        "44454" + "11142" + "00240" + "01420" + "02410" + "03200" + "13000", // 7
        "13431" + "42034" + "33133" + "13431" + "33133" + "42034" + "13431", // 8
        "12320" + "42142" + "51044" + "53144" + "12243" + "10141" + "33420"  // 9
    };

    internal static int[] DigitInk(BitmapData pixels, int left, int top, int width, int height)
    {
        // Average each cell by pixel coverage so that thin strokes survive rescaling.
        var ink = new int[35];
        for (int y = 0; y < height * 7; y++)
            for (int x = 0; x < width * 5; x++)
                ink[(y / height) * 5 + x / width] += Green(pixels, left + x / 5, top + y / 7);
        for (int i = 0; i < ink.Length; i++) ink[i] /= width * height;
        return ink;
    }

    private static int DigitError(int[] ink, string pattern)
    {
        int error = 0;
        for (int i = 0; i < ink.Length; i++)
        {
            int diff = ink[i] - (pattern[i] - '0') * 51;
            error += diff * diff;
        }
        return error;
    }

    private static int Classify(BitmapData pixels, int left, int top, int width, int height)
    {
        var ink = DigitInk(pixels, left, top, width, height);
        int best = 35 * 90 * 90, result = -1;
        for (int d = 0; d < Digits.Length; d++)
        {
            int error = DigitError(ink, Digits[d]);
            if (error < best)
            {
                best = error;
                result = d + 2;
            }
        }
        // At small sizes the upright of a four can land a whole column left of
        // the template. Only accept the fallback with both continuous strokes.
        if (result < 0 && height >= 6)
        {
            for (int row = height / 2; row < height - 1; row++)
            {
                int x = 0;
                while (x < width && Green(pixels, left + x, top + row) >= 120)
                    x++;
                if (x != width)
                    continue;
                for (int column = width / 2; column < width - 1; column++)
                {
                    int y = 0;
                    while (y < height && Green(pixels, left + column, top + y) >= 120)
                        y++;
                    if (y == height)
                        return 4;
                }
            }
        }
        return result;
    }
}
