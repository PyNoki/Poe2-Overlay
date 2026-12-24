using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

// Local recognition data. No artwork or prices are stored in the index.
internal sealed class RitualIcon
{
    public string Name, BaseType, Category;
    public string[] SharedNames;
    public int Width, Height;
    public byte[] Fingerprint;
    public byte[] Detail;
    public float[] Hue;
}

internal static class RitualIcons
{
    private static readonly Lazy<RitualIcon[]> Catalog = new Lazy<RitualIcon[]>(ReadCatalog);
    private static readonly byte[] BitCount = Counts();
    internal static int Count { get { return Catalog.Value.Length; } }
    // The copied base can change across game versions. Check known unique
    // footprints by name, allowing new rewards missing from the local index.
    internal static bool FitsUnique(string name, int width, int height)
    {
        bool known = false;
        foreach (var icon in Catalog.Value)
        {
            if (!String.Equals(name, icon.Name, StringComparison.OrdinalIgnoreCase) &&
                !Array.Exists(icon.SharedNames, n => String.Equals(name, n, StringComparison.OrdinalIgnoreCase))) continue;
            known = true;
            // Match the narrow staff and centred focus exceptions in Identify.
            if (icon.Height == height && (icon.Width == width ||
                (width == 2 && height == 4 && icon.Width == 1))) return true;
            if (width == 2 && height == 3 && icon.Width == 2 && icon.Height == 2 &&
                icon.BaseType.EndsWith(" Focus", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return !known;
    }

    internal static IEnumerable<RitualIcon> UncutGems
    {
        get
        {
            foreach(var icon in Catalog.Value)
                if(icon.Category == "uncutgems") yield return icon;
        }
    }

    private static byte[] Counts()
    {
        byte[] bits = new byte[256];
        for (int i = 1; i < bits.Length; i++)
            bits[i] = (byte)(bits[i >> 1] + (i & 1));
        return bits;
    }

    private static RitualIcon[] ReadCatalog()
    {
        var icons = new List<RitualIcon>();
        using (var input = typeof(RitualIcons).Assembly.GetManifestResourceStream("Ritual.idx"))
        {
            if (input == null)
                return icons.ToArray();
            using (var reader = new BinaryReader(input))
            {
                if (reader.ReadInt32() != RitualFeatures.Version)
                    return icons.ToArray();
                while (input.Position < input.Length)
                {
                    var icon = new RitualIcon
                    {
                        Name = reader.ReadString(), BaseType = reader.ReadString(), Category = reader.ReadString(),
                        SharedNames = reader.ReadString().Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries),
                        Width = reader.ReadByte(), Height = reader.ReadByte(),
                        Fingerprint = reader.ReadBytes(RitualFeatures.Bytes)
                    };
                    if (icon.Width == 1 && icon.Height == 1)
                    {
                        icon.Detail = reader.ReadBytes(RitualFeatures.Bytes);
                        icon.Hue = new[] { reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle() };
                    }
                    icons.Add(icon);
                }
            }
        }
        return icons.ToArray();
    }

    internal static RitualIcon Identify(Bitmap picture, Rectangle area, int width, int height)
    {
        int error, next;
        bool single = width == 1 && height == 1;
        bool framed = single && RitualFeatures.HasSilverFrame(picture, area);
        var match = Closest(picture, area, width, height, out error, out next, false, framed);
        // Some quarterstaves have a single-column thumbnail centred on a
        // two-column footprint. Compare that representation separately.
        if (width == 2 && height == 4)
        {
            var inner = new Rectangle(area.Left + area.Width / 4, area.Top, area.Width / 2, area.Height);
            int narrowError, narrowNext;
            var narrow = Closest(picture, inner, 1, 4, out narrowError, out narrowNext);
            if (narrowError < error)
            {
                match = narrow;
                next = Math.Min(error, narrowNext);
                error = narrowError;
            }
            else
                next = Math.Min(next, narrowError);
        }
        // The icon can sit a couple of pixels off the cell centre. Keep the
        // strongest competitor across alignments, including nearby lookalikes.
        int limit = single ? 375 : 399;
        Rectangle bestArea = area;
        bool tall = (width == 2 && height == 3) || (width == 1 && height >= 3);
        if (single && error >= 125 && error <= 680 && (next - error < 66 || error > limit)
            || tall && error > limit && error <= 480 && next - error > 90)
        {
            for (int y = -2; y <= 2; y++)
            for (int x = -2; x <= 2; x++)
            {
                if (x == 0 && y == 0) continue;
                int local, runner;
                Rectangle shifted = area;
                shifted.Offset(x, y);
                var other = Closest(picture, shifted, width, height, out local, out runner, false, framed);
                if (local < error)
                {
                    next = Math.Min(runner, other == match ? next : error);
                    error = local;
                    match = other;
                    bestArea = shifted;
                }
                else
                    next = Math.Min(next, other == match ? runner : local);
            }
        }
        // Some Foci occupy 2x3 slots but use a centred 2x2 icon. Only retry
        // weak full-size matches, keeping both sets of competitors in play.
        if (width == 2 && height == 3 && error > limit)
        {
            var square = new Rectangle(area.Left, area.Top + (area.Height - area.Width) / 2,
                area.Width, area.Width);
            int squareError, squareNext;
            var focus = Closest(picture, square, 2, 2, out squareError, out squareNext);
            if (focus != null && focus.Name.Length != 0 &&
                focus.BaseType.EndsWith(" Focus", StringComparison.OrdinalIgnoreCase) &&
                squareError <= 325 && Math.Min(error, squareNext) - squareError >= 100)
                return focus;
        }
        // For a close match, check the central artwork independently of the
        // stack digits, frame and the lower part a price badge can cover.
        if (single && match != null && match.Name.Length != 0 &&
            error < 555 && (framed || next - error < 66 || error > limit))
        {
            int detailError, detailNext;
            var detail = Closest(picture, bestArea, 1, 1, out detailError, out detailNext, true, framed);
            if (detail == match && detailError <= 341 && detailNext - detailError >= (framed ? 130 : 80))
                return detail;
            if (framed) return null;
        }
        // Reject both weak similarities and lookalikes. A known shared icon is
        // deliberately in the index with no name, so it can block false matches.
        if (match == null || match.Name.Length == 0 || error > limit || next - error < 66)
            return null;
        return match;
    }

    // Only a verified fixed storage slot may disambiguate shared artwork.
    // Other scans still reject these icons if the item has no unique name.
    internal static bool MatchesSlot(Bitmap picture, Rectangle area, string expected, string category)
    {
        int best = Int32.MaxValue, wanted = Int32.MaxValue;
        ScoreSlot(picture, area, expected, category, ref best, ref wanted);
        return wanted < 830 && wanted <= best + 45;
    }

    // Several Liquids and bone tiers have nearly identical silhouettes.
    // Keep the best competing match across shifts, so a poor alignment
    // cannot turn a different item into the expected one.
    internal static bool MatchesSpecialSlot(Bitmap picture, Rectangle area, string expected, string category)
    {
        int best = Int32.MaxValue, wanted = Int32.MaxValue;
        bool similar = category == "delirium" || category == "abyss";
        int radius = (int)Math.Ceiling(area.Width / 40.0) + 1;
        for (int ring = 0; ring <= radius; ring++)
        {
            for (int y = -ring; y <= ring; y++)
            for (int x = -ring; x <= ring; x++)
            {
                if (Math.Max(Math.Abs(x), Math.Abs(y)) != ring) continue;
                Rectangle shifted = area;
                shifted.Offset(x, y);
                ScoreSlot(picture, shifted, expected, category, ref best, ref wanted);
            }
            if (best < 280 || (best < 400 && (!similar || ring >= 2))) break;
        }
        if (wanted == best) return wanted < 720;
        // At fractional scales a bevel pixel can reverse a near tie.
        // Require the expected icon to win again with both margins.
        if (!similar || wanted > 400 || wanted - best > 12) return false;
        foreach (int margin in new[] { -1, 1 })
        {
            int alternative = Int32.MaxValue, expectedScore = Int32.MaxValue;
            ScoreSlot(picture, Rectangle.Inflate(area, margin, margin), expected, category,
                ref alternative, ref expectedScore);
            if (expectedScore != alternative || expectedScore > 520) return false;
        }
        return true;
    }

    private static void ScoreSlot(Bitmap picture, Rectangle area, string expected, string category,
        ref int best, ref int wanted)
    {
        var full = RitualFeatures.Describe(picture, area, 1, 1, false);
        var center = RitualFeatures.Describe(picture, area, 1, 1, false, true);
        if (full == null || center == null) return;
        foreach (var icon in Catalog.Value)
        {
            if (icon.Category != category || icon.Detail == null) continue;
            int distance = 0;
            for (int i = 0; i < full.Length; i++)
                distance += BitCount[full[i] ^ icon.Fingerprint[i]] + BitCount[center[i] ^ icon.Detail[i]];
            if (distance < best) best = distance;
            if (distance < wanted && (icon.Name == expected || Array.IndexOf(icon.SharedNames,expected)>=0))
                wanted = distance;
        }
    }

    internal static RitualIcon Closest(Bitmap picture, Rectangle area, int width, int height, out int error, out int next,
        bool detail = false, bool framed = false)
    {
        var bits = RitualFeatures.Describe(picture, area, width, height, false, detail, framed);
        RitualIcon best = null;
        error = next = RitualFeatures.Bytes * 8;
        if (bits == null)
            return null;
        float[] hue = detail ? RitualFeatures.Hue(picture, area) : null;
        foreach (var candidate in Catalog.Value)
        {
            if (candidate.Width != width || candidate.Height != height)
                continue;
            int distance = 0;
            var pattern = detail ? candidate.Detail : candidate.Fingerprint;
            for (int i = 0; i < bits.Length; i++)
                distance += BitCount[bits[i] ^ pattern[i]];
            if (detail && hue != null && candidate.Hue != null)
            {
                double similarity = 0;
                for (int i = 0; i < 3; i++)
                    similarity += hue[i] * candidate.Hue[i];
                distance += (int)(155 * (1 - similarity));
            }
            if (distance < error)
            {
                next = error;
                error = distance;
                best = candidate;
            }
            else if (distance < next)
                next = distance;
        }
        return best;
    }
}

// Project local colour and silhouette contrast onto fixed random directions.
// Each projection stores just a sign. Use the same code at indexing and scan time.
internal static class RitualFeatures
{
    public const int Version = 3, Bytes = 256;
    private const int Size = 16, Channels = 3, Samples = 24;
    private static readonly int[] Projection = Directions();

    private static int[] Directions()
    {
        var output = new int[Bytes * 8 * Samples];
        var random = new Random(18423);
        for (int i = 0; i < output.Length; i++)
            output[i] = random.Next(Size * Size * Channels);
        return output;
    }

    // Saturated central pixels distinguish Omens with the same outline.
    public static float[] Hue(Bitmap picture, Rectangle area)
    {
        var hue = new float[3];
        int samples = 0;
        int step = Math.Max(1, area.Width / 36);
        for (int y = area.Height / 5; y < area.Height * .62; y += step)
        for (int x = area.Width / 5; x < area.Width * .8; x += step)
        {
            Color pixel = picture.GetPixel(area.Left + x, area.Top + y);
            float mean = (pixel.R + pixel.G + pixel.B) / 3f;
            float r = pixel.R - mean, g = pixel.G - mean, b = pixel.B - mean;
            if (pixel.A < 160 || r*r + g*g + b*b < 2700) continue;
            hue[0] += r;
            hue[1] += g;
            hue[2] += b;
            samples++;
        }
        double length = Math.Sqrt(hue[0]*hue[0] + hue[1]*hue[1] + hue[2]*hue[2]);
        if (samples < 5 || length < 24 * samples)
            return null;
        for (int i = 0; i < hue.Length; i++) hue[i] /= (float)length;
        return hue;
    }

    // The game desaturates some rewards. Use the green channel for these
    // silhouettes, since the red or blue slot tint would skew the shape.
    private static bool Muted(Bitmap picture, Rectangle area)
    {
        int red = 0, neutral = 0, light = 0;
        for (int y = 1; y < 24; y++)
        for (int x = 1; x < 24; x++)
        {
            Color p = picture.GetPixel(area.Left + x * area.Width / 24, area.Top + y * area.Height / 24);
            if (p.R > 22 && p.R < 65 && p.G < 12 && p.B < 12)
                red++;
            if (p.G < 25) continue;
            light++;
            if (Math.Abs(p.G-p.R) <= 9 && Math.Abs(p.G-p.B) <= 9)
                neutral++;
        }
        return red >= 40 || (light > 30 && neutral > light * .82);
    }

    // A carried-over reward can have a silver border and a lower-right stamp.
    // Look for two long neutral lines before masking any of the icon.
    public static bool HasSilverFrame(Bitmap picture, Rectangle area)
    {
        if (area.Width < Size || area.Height < Size || !new Rectangle(Point.Empty, picture.Size).Contains(area))
            return false;
        for (int side = 0; side < 2; side++)
        {
            bool found = false;
            for (int i = 0; !found && i < area.Height / 10; i++)
            {
                int y = side == 0 ? area.Top + i : area.Bottom - i - 1;
                int hits = 0;
                for (int j = 2; j < 18; j++)
                {
                    Color pixel = picture.GetPixel(area.Left + j * area.Width / 20, y);
                    if (pixel.G >= 38 && Math.Abs(pixel.R - pixel.G) <= 8 && Math.Abs(pixel.B - pixel.G) <= 10)
                        hits++;
                }
                found = hits >= 12;
            }
            if (!found) return false;
        }
        return true;
    }

    public static byte[] Describe(Bitmap picture, Rectangle area, int width, int height, bool reference,
        bool detail = false, bool framed = false)
    {
        if (area.Width < Size || area.Height < Size || !new Rectangle(Point.Empty, picture.Size).Contains(area))
            return null;
        int[] sums = new int[Size * Size * Channels];
        int[] counts = new int[Size * Size];
        bool muted = framed || (!reference && (width > 1 || height > 1) && Muted(picture, area));
        BitmapData src = picture.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var row = new byte[area.Width * 4];
            for (int y = 0; y < area.Height; y++)
            {
                Marshal.Copy(IntPtr.Add(src.Scan0, y * src.Stride), row, 0, row.Length);
                int gy = (2 * y + 1) * Size / (2 * area.Height);
                for (int x = 0; x < area.Width; x++)
                {
                    int gx = (2 * x + 1) * Size / (2 * area.Width);
                    // Exclude stack counters, rarity ornaments and grid trim.
                    if (detail && (gx < 2 || gx >= 14 || gy < 2 || gy >= 10))
                        continue;
                    if (gx < 6 && gy < 5 && width == 1 && height == 1 ||
                        gx * width < 4 && gy * height < 4 ||
                        (Size - 1 - gx) * width < 4 && (Size - 1 - gy) * height < 4)
                        continue;
                    int cell = gy * Size + gx;
                    counts[cell]++;
                    if (framed && (gx == 0 || gy == 0 || gx == Size-1 || gy == Size-1 || (gx >= 10 && gy >= 10)))
                        continue;
                    for (int c = 0; c < Channels; c++)
                    {
                        int b = row[x * 4 + c];
                        if (reference)
                            b = (b * row[x * 4 + 3] + 127) / 255;
                        else if (muted)
                            b = row[x * 4 + 1];
                        else
                            b = Math.Max(0, b - (c == 0 ? 30 : 4));
                        sums[cell * Channels + c] += b;
                    }
                }
            }
        }
        finally { picture.UnlockBits(src); }
        var mean = new int[Channels];
        int bins = 0;
        for (int j = 0; j < counts.Length; j++)
        {
            if (counts[j] == 0) continue;
            bins++;
            for (int c = 0; c < Channels; c++)
                mean[c] += (sums[j * Channels + c] /= counts[j]);
        }
        if (bins == 0)
            return null;
        int energy = 0;
        for (int j = 0; j < sums.Length; j++)
        {
            if (counts[j / Channels] == 0) continue;
            sums[j] -= mean[j % Channels] / bins;
            energy += sums[j] * sums[j];
        }
        if (energy < bins * Channels * 28)
            return null;
        byte[] code = new byte[Bytes];
        int index = 0;
        for (int bit = 0; bit < Bytes * 8; bit++)
        {
            int value = 0;
            for (int j = 0; j < Samples / 2; j++)
                value += sums[Projection[index++]] - sums[Projection[index++]];
            if (value > 0)
                code[bit >> 3] |= (byte)(1 << (bit & 7));
        }
        return code;
    }
}
