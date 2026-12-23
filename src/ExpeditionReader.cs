using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal sealed class ExpeditionRow
{
    public readonly Rectangle Bounds;
    public readonly string Text;
    public readonly RitualItem Ritual;

    public ExpeditionRow(Rectangle bounds, string text, RitualItem ritual = null)
    {
        Bounds = bounds;
        Text = ritual == null ? RuneshapeCatalog.CleanLabel((text ?? "").Trim()) : text;
        Ritual = ritual;
    }
}

internal static class ExpeditionReader
{
    // Recheck once if a tooltip, fade or transient effect obscured a label.
    // Use one complete page for pricing so a change cannot mix two lists.
    internal static async Task<ExpeditionRow[]> ReadPageAsync(Bitmap frame,
        Func<Task<Bitmap>> captureAgain, CancellationToken token, Action<Bitmap, ExpeditionRow[]> pageRead = null)
    {
        var rows = await ReadAsync(frame, token);
        token.ThrowIfCancellationRequested();
        if (rows.All(row => RuneshapeCatalog.Known(ExpeditionPricing.Parse(row))))
        {
            if (pageRead != null && rows.Length > 0) pageRead(frame, rows);
            return rows;
        }
        using (Bitmap retry = await captureAgain())
        {
            token.ThrowIfCancellationRequested();
            rows = await ReadAsync(retry, token);
            token.ThrowIfCancellationRequested();
            if (pageRead != null && rows.Length > 0) pageRead(retry, rows);
            return rows;
        }
    }

    public static async Task<ExpeditionRow[]> ReadAsync(Bitmap frame, CancellationToken token = default(CancellationToken))
    {
        if (frame == null)
            throw new ArgumentNullException("frame");
        var rows = new List<ExpeditionRow>();
        var rectangles = FindRows(frame);
        // Neighboring effects can stretch the measured right edge of one row.
        // Align such outliers to the other choices in the same list.
        int right = rectangles.Count < 3 ? 0 :
            rectangles.Select(r => r.Right).OrderBy(x => x).ElementAt(rectangles.Count / 2);
        foreach (Rectangle bounds in rectangles)
        {
            token.ThrowIfCancellationRequested();
            Rectangle row = bounds;
            int deviation = Math.Abs(bounds.Right - right);
            if (right > 0 && deviation > bounds.Width / 40 && deviation < bounds.Width / 5)
                row.Width = right - bounds.X;
            rows.Add(await ReadLabel(frame, row, token).ConfigureAwait(false));
        }
        return rows.ToArray();
    }

    // A plausible last word alone does not mean OCR saw the quantity, tier
    // or the first word. Check both edges and retry locally before pricing.
    private static async Task<ExpeditionRow> ReadLabel(Bitmap frame, Rectangle row, CancellationToken token)
    {
        var area = LabelArea(frame, row);
        ExpeditionRow best = null;
        int bestScore = -1;
        for (int pass = 0; pass < 4; pass++)
        {
            token.ThrowIfCancellationRequested();
            // Normalize by text height too. A short name beside a large
            // number of tiles can leave the multiplier isolated at scale.
            int width = pass == 0 ? 680 : pass == 1 ? 510 : pass == 2 ?
                40 * area.Width / area.Height : 1020;
            int height = (int)Math.Round(area.Height * (double)width / area.Width);
            using (var label = new Bitmap(width + width / 34, height, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(label))
                using (var attributes = new ImageAttributes())
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.Clear(pass == 3 ? Color.White : Color.FromArgb(195, 183, 160));
                    if (pass == 3)
                    {
                        // Suppress parchment texture on the last pass.
                        var contrast = new ColorMatrix();
                        contrast.Matrix00 = contrast.Matrix11 = contrast.Matrix22 = 2.3f;
                        contrast.Matrix40 = contrast.Matrix41 = contrast.Matrix42 = -.54f;
                        attributes.SetColorMatrix(contrast);
                    }
                    g.DrawImage(frame, new Rectangle(0, 0, width, height), area.X, area.Y,
                        area.Width, area.Height, GraphicsUnit.Pixel, attributes);
                }
                VendorOcrLine[] lines = await VendorOcr.ReadAsync(label).ConfigureAwait(false);
                if (lines.Length == 0 || lines.Max(l => l.Bounds.Right) < width * .935 ||
                    SkippedPrefix(label, lines.Min(l => l.Bounds.Left))) continue;
                // OCR may return the multiplier separately from the name.
                string text = String.Join(" ", lines.OrderBy(l => l.Bounds.Left).Select(l => l.Text));
                var candidate = new ExpeditionRow(row, text);
                var parsed = ExpeditionPricing.Parse(candidate);
                if (!parsed.UnitOnly && (parsed.Quantity <= 0 || !parsed.Name.Any(Char.IsLetter))) continue;
                bool known = RuneshapeCatalog.Known(parsed);
                bool explicitLabel = parsed.UnitOnly || RuneshapeCatalog.Kind(candidate.Text) != null ||
                    Regex.IsMatch(candidate.Text, @"^\d+x\s|\sx\d+$", RegexOptions.IgnoreCase);
                if (known && explicitLabel) return candidate;
                // Preserve legible new names for exact matching by the market
                // feeds. Never substitute a similarly spelled item or level.
                int score = (known ? 4 : 0) + (explicitLabel ? 2 : 0);
                if (score > bestScore) { best = candidate; bestScore = score; }
            }
        }
        return best ?? new ExpeditionRow(row, "");
    }

    private static bool SkippedPrefix(Bitmap label, int firstWord)
    {
        int first = label.Width / 60, end = Math.Min(label.Width, firstWord - Math.Max(4, label.Height / 10));
        if (end <= first) return false;
        var pixels = label.LockBits(new Rectangle(Point.Empty, label.Size), ImageLockMode.ReadOnly,
            PixelFormat.Format24bppRgb);
        try
        {
            int ink = 0;
            for (int x = first; x < end; x++)
                for (int y = label.Height / 3; y < label.Height * 2 / 3; y++)
                    if (Green(pixels, x, y) < 95 && ++ink > label.Height / 2) return true;
            return false;
        }
        finally { label.UnlockBits(pixels); }
    }

    // The script heading is unreliable in Windows OCR. Find each wide parchment
    // strip from its bright top edge, then check for all three engraved runes.
    private static List<Rectangle> FindRows(Bitmap frame)
    {
        var rows = new List<Rectangle>();
        int width = frame.Width;
        int height = frame.Height;
        if (height < 140 || width < 220)
            return rows;

        var area = new Rectangle(0, 0, width, height);
        BitmapData pixels = frame.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            // Scale the search from screen height. The supplied frame can be
            // the complete client or just the left side containing the panel.
            int jump = Math.Max(1, height / 600);
            int dy = Math.Max(2, height / 230);
            int gap = Math.Max(8, height / 40);
            for (int y = dy; y < height - dy; y++)
            {
                int first = -1, last = -1, hits = 0;
                for (int x = 0; x < width + jump; x += jump)
                {
                    if (x < width)
                    {
                        int green = Green(pixels, x, y);
                        if (green >= 133 && green - Green(pixels, x, y - dy) > 30 &&
                            Marshal.ReadByte(pixels.Scan0, y * pixels.Stride + x * 3 + 2) > 117)
                        {
                            if (first < 0) first = x;
                            last = x;
                            hits++;
                        }
                        if (first < 0 || x - last < gap)
                            continue;
                    }
                    int span = Math.Min(width, last + jump) - first;
                    if (first >= 0 && span >= Math.Max(150, height * .26) &&
                        span <= Math.Max(height * .85, width * .95) && hits * jump >= span * .65)
                    {
                        Rectangle row = FindParchment(pixels, first, y, span);
                        if (!row.IsEmpty && HasRunes(pixels, row, 3, 165))
                        {
                            rows.Add(row);
                            y = row.Bottom - 1;
                            break;
                        }
                    }
                    first = last = -1;
                    hits = 0;
                }
            }
            if (rows.Count >= 2)
                rows = ReadColumn(pixels, rows);
        }
        finally { frame.UnlockBits(pixels); }
        return rows;
    }

    // A scrolled list has a clipped strip at either end, darker tiles near
    // the bottom, and occasionally bright effects outside the scrollbar.
    // Use matching strips to establish the column, then measure the actual
    // separators. Never infer a reward from a gap or a fixed row count.
    private static List<Rectangle> ReadColumn(BitmapData pixels, List<Rectangle> seeds)
    {
        int left = seeds.Select(r => r.Left).OrderBy(x => x).ElementAt(seeds.Count / 2);
        int right = seeds.Select(r => r.Right).OrderBy(x => x).ElementAt(seeds.Count / 2);
        int width = right - left;
        var anchors = seeds.Where(r => Math.Abs(r.Left - left) < width / 30 &&
            Math.Abs(r.Right - right) < width / 30).ToArray();
        if (anchors.Length < 2) return seeds;

        var found = new List<Rectangle>();
        int start = -1, lastPaper = -1;
        int end = Math.Min(pixels.Height, anchors.Last().Bottom + width);
        for (int y = Math.Max(0, anchors.First().Top - width); y < end; y++)
        {
            int paper = 0;
            // Closely spaced lettering can coincide with every other probe.
            // Sample densely so the text baseline cannot split a row in two.
            for (int x = 46; x <= 96; x++)
                if (Green(pixels, left + x * width / 100, y) > 124) paper++;
            if (paper >= 16)
            {
                if (start < 0) start = y;
                lastPaper = y;
                continue;
            }
            // Bridge a thin line of dark lettering within the strip.
            if (start < 0 || y - lastPaper <= Math.Max(1, width / 220)) continue;
            Rectangle row = Rectangle.FromLTRB(left, start, right, lastPaper + 1);
            start = -1;
            if (row.Height >= width * .067 && row.Height < width * .2 &&
                HasRunes(pixels, row, 3, 151))
                found.Add(row);
        }
        return found.Count >= anchors.Length ? found : seeds;
    }

    private static int Green(BitmapData pixels, int x, int y)
    {
        return Marshal.ReadByte(pixels.Scan0, y * pixels.Stride + x * 3 + 1);
    }

    private static Rectangle FindParchment(BitmapData pixels, int first, int top, int width)
    {
        // A long description can wrap. Find the dark separator below the text
        // rather than assuming all choices are the same height.
        int bottom = top + (int)(width * .024);
        int limit = Math.Min(pixels.Height, top + width / 5);
        for (; bottom < limit; bottom++)
        {
            int paper = 0;
            // Sample the whole strip densely. A few isolated probes can all
            // land inside dark letters and cut the row off at its baseline.
            for (int i = 2; i < 62; i++)
                if (Green(pixels, first + i * width / 64, bottom) > 128)
                    paper++;
            if (paper <= 18)
                break;
        }
        if (bottom >= limit || bottom - top < width * .064)
            return Rectangle.Empty;

        // Refine the horizontal bounds from the first bright rune and the
        // end of the paper. Effects next to the menu can obscure its edges.
        int middle = (top + bottom) / 2;
        int left = Math.Max(0, first - width / 10);
        for (; left < first + width / 20; left++)
        {
            int highlights = 0;
            for (int i = -6; i <= 6; i++)
                if (Green(pixels, left, middle + i * width / 220) > 157)
                    highlights++;
            if (highlights >= 5)
                break;
        }
        left = Math.Max(0, left - width / 70);
        int right = Math.Min(pixels.Width - 1, first + width + width / 32);
        for (; right > first + width * .9; right--)
        {
            int highlights = 0;
            for (int i = -8; i <= 8; i++)
                if (Green(pixels, right, middle + i * width / 260) > 143)
                    highlights++;
            if (highlights >= 8)
                break;
        }
        return Rectangle.FromLTRB(left, top, Math.Min(pixels.Width, right + width / 150), bottom);
    }

    // The game moves the label below the engravings when it won't fit next
    // to them. In this layout the quantity can start under any of the tiles.
    private static bool Stacked(Rectangle row) { return row.Height >= row.Width * .115; }

    private static Rectangle LabelArea(Bitmap frame, Rectangle row)
    {
        int inset = Math.Max(1, row.Width / 180);
        if (Stacked(row))
            return Rectangle.FromLTRB(row.Left + inset, row.Top + row.Height * 56 / 100,
                row.Right - inset, row.Bottom - inset);
        var data = frame.LockBits(row, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var local = new Rectangle(Point.Empty, row.Size);
            // Engravings extend above and below the lettering. Count the
            // actual tiles so long labels are never cropped to a fixed slot.
            int tiles = 3;
            while (tiles < 6 && HasRunes(data, local, tiles + 1, 151)) tiles++;
            return Rectangle.FromLTRB(row.Left + row.Width * tiles / 12, row.Top + inset,
                row.Right - inset, row.Bottom - inset);
        }
        finally { frame.UnlockBits(data); }
    }

    private static bool HasRunes(BitmapData pixels, Rectangle row, int tiles, int threshold)
    {
        // Undiscovered combinations have three shaded placeholders instead.
        int icon = row.Width / 12;
        int top = Stacked(row) ? row.Top : row.Top + (row.Height - icon) / 2;
        if (top + icon / 8 < 0 || top + (int)Math.Ceiling(icon * .82) > pixels.Height)
            return false;
        int step = Math.Max(1, icon / (tiles > 3 ? 35 : 16));
        for (int slot = 0; slot < tiles; slot++)
        {
            int light = 0, dark = 0, edgeInk = 0, samples = 0;
            int start = row.Left + slot * icon;
            for (int y = icon / 8; y < icon * .82; y += step)
                for (int x = icon / 6; x < icon * .94; x += step)
                {
                    int green = Green(pixels, start + x, top + y);
                    if (green > threshold) light++;
                    if (green < 115) dark++;
                    if (green < 124 && (y < icon * .26 || y > icon * .74)) edgeInk++;
                    samples++;
                }
            if (light < samples * .28 || dark < samples * .035)
                return false;
            if (slot >= 3 && edgeInk < samples * .006) return false;
        }

        return true;
    }
}

// Reuse the embedded item catalogue for identities, never for prices.
internal static class RuneshapeCatalog
{
    private static readonly Dictionary<string, string> Categories = new Dictionary<string, string>();
    private static readonly Dictionary<string, string> Gems = new Dictionary<string, string>();
    private static readonly Regex GemLabel = new Regex(
        @"^(?<kind>Skill|Support|Spirit|Lineage Support)(?: Gem)?(?:\s+Level\s*\d{1,2})?\s*[:\-]\s*(?<name>.+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    internal static readonly Regex LevelSuffix = new Regex(@"\s+\(Level (\d{1,2})\)$", RegexOptions.IgnoreCase);

    static RuneshapeCatalog()
    {
        foreach (var row in ItemCatalog.Read("FilterBases.tsv"))
        {
            if (row.Length != 3) continue;
            switch (row[0])
            {
                case "Other Gems":
                    // The trade catalogue uses the in-game capitalization.
                    string name = row[1] == "Fragments of the Past" ? "Fragments Of The Past" :
                        row[1] == "Fist of Kalguur" ? "Fist Of Kalguur" : row[1];
                    Gems[ExpeditionPricing.Key(name)] = name;
                    break;
                case "Currency": case "Runes": case "Expedition": case "Verisium":
                case "Ritual": case "Fragments": case "Essences": case "Lineage Support Gems":
                    Categories[ExpeditionPricing.Key(row[1])] = row[0].Replace(" ", "");
                    break;
            }
        }
    }

    internal static bool IsNamedGem(string name)
    {
        return Gems.ContainsKey(ExpeditionPricing.Key(LevelSuffix.Replace(name ?? "", "")));
    }

    internal static bool Known(ExpeditionResult result)
    {
        return result.UnitOnly || (result.Quantity > 0 &&
            (Category(ExpeditionPricing.Key(result.Name)) != null || IsNamedGem(result.Name)));
    }

    internal static string Category(string key)
    {
        string category;
        return Categories.TryGetValue(key, out category) ? category : null;
    }

    internal static string CleanLabel(string text)
    {
        // A narrow leading 1 is frequently read as I or l. Limit repairs to
        // an explicit multiplier, never digits in a gem level or item name.
        text = Regex.Replace(text, @"^([0-9Iil|]{1,5})\s*[xX×]\s*(?=\p{L})",
            m => Regex.Replace(m.Groups[1].Value, "[Iil|]", "1") + "x ");
        text = Regex.Replace(text, @"(?<=\p{L})[’‘•](?=s\b)", "'");
        if (Regex.IsMatch(text, @"^Verisium\s+Pil[elc][.,'’\]]?$", RegexOptions.IgnoreCase))
            return "Verisium Pile";
        var match = GemLabel.Match(text);
        if (!match.Success) return text;
        string name = match.Groups["name"].Value;
        // OCR sometimes loses the short word between "of" and the final
        // noun. Accept a repair only when it resolves to a known cut gem.
        string canonical;
        if (!Gems.TryGetValue(ExpeditionPricing.Key(name), out canonical))
        {
            string repaired = Regex.Replace(name, @"\bof\s+(?:[Il]he\s+)?", "of the ", RegexOptions.IgnoreCase);
            if (!Gems.TryGetValue(ExpeditionPricing.Key(repaired), out canonical))
                return text;
        }
        return text.Substring(0, match.Groups["name"].Index) + canonical;
    }

    internal static string Kind(string text)
    {
        var match = GemLabel.Match(text ?? "");
        return match.Success ? match.Groups["kind"].Value : null;
    }
}
