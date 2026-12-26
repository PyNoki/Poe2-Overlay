using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

internal sealed class LootScreenHit
{
    internal readonly Rectangle Bounds;
    internal readonly FilterEntry Entry;

    internal LootScreenHit(Rectangle bounds, FilterEntry entry)
    {
        Bounds = bounds;
        Entry = entry;
    }
}

// All rectangles refer to the original game capture. Only the matching catalog
// entries and their positions leave the reader, never unrelated screen text.
internal static class LootScreenReader
{
    private const int Overlap = 768;

    internal static async Task<LootScreenHit[]> ReadAsync(Bitmap frame, FilterEntry[] entries, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var resolve = LootLabelMatch.Resolver(entries, true);
        var hits = new List<LootScreenHit>();
        var boxes = GroundLabels.Find(frame, includeMidtones: true);
        // The ground reader isolates dense piles and normalizes each caption
        // independently. Limit work between cancellation checks to one batch.
        for (int first = 0; first < boxes.Length; first += 30)
        {
            token.ThrowIfCancellationRequested();
            var batch = boxes.Skip(first).Take(30).ToArray();
            var text = await GroundOcr.ReadAsync(frame, batch).ConfigureAwait(false);
            for (int i = 0; i < batch.Length; i++)
            {
                var entry = resolve(text[i]);
                if (entry != null) hits.Add(new LootScreenHit(batch[i], entry));
            }
        }

        // Plain, borderless and high-saturation filter styles need a second
        // pass over the original pixels. Don't shrink an ultrawide screenshot.
        foreach (Rectangle tile in Tiles(frame.Size))
        {
            token.ThrowIfCancellationRequested();
            int maxScale = frame.Height < 900 && frame.Width <= 2000 ? 2 : 1;
            for (int scale = 1; scale <= maxScale; scale++)
            {
                var lines = await ReadAreaAsync(frame, tile, scale).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                hits.AddRange(PlainHits(lines, tile, resolve, scale).Where(h => InTile(h.Bounds, tile, frame.Size)));
            }
        }
        return Merge(hits);
    }

    internal static IEnumerable<Rectangle> Tiles(Size size)
    {
        const int side = 4000;
        for (int y = 0; ; y += side - Overlap)
        {
            for (int x = 0; ; x += side - Overlap)
            {
                yield return new Rectangle(x, y, Math.Min(side, size.Width - x), Math.Min(side, size.Height - y));
                if (x + side >= size.Width) break;
            }
            if (y + side >= size.Height) break;
        }
    }

    // Reserve half the overlap at internal edges for context. A caption is
    // read from the side where its first and last words are least likely to
    // be cut off, even if the other side found a plausible shorter name.
    internal static bool InTile(Rectangle box, Rectangle tile, Size frame)
    {
        int x = box.Left + box.Width / 2, y = box.Top + box.Height / 2;
        return (tile.Left == 0 || x >= tile.Left + Overlap / 2) &&
            (tile.Top == 0 || y >= tile.Top + Overlap / 2) &&
            (tile.Right == frame.Width || x < tile.Right - Overlap / 2) &&
            (tile.Bottom == frame.Height || y < tile.Bottom - Overlap / 2);
    }

    // Windows can split a single name across several lines or group separate
    // labels into one. Reassemble horizontally adjacent words before resolving
    // any text, so a suffix like "Orb of Augmentation" cannot stand alone.
    internal static List<List<VendorOcrWord>> Captions(VendorOcrLine[] lines)
    {
        var rows = new List<List<VendorOcrWord>>();
        foreach (var word in lines.SelectMany(l => l.Words).OrderBy(w => w.Bounds.Left))
        {
            var box = word.Bounds;
            var row = rows.LastOrDefault(r =>
            {
                var prev = r[r.Count - 1].Bounds;
                int overlap = Math.Min(prev.Bottom, box.Bottom) - Math.Max(prev.Top, box.Top);
                return overlap * 2 >= Math.Min(prev.Height, box.Height) &&
                    box.Left - prev.Right <= Math.Max(prev.Height, box.Height);
            });
            if (row == null)
            {
                row = new List<VendorOcrWord>();
                rows.Add(row);
            }
            row.Add(word);
        }
        return rows;
    }

    internal static IEnumerable<LootScreenHit> PlainHits(VendorOcrLine[] lines, Rectangle tile,
        Func<string, FilterEntry> resolve, int scale = 1)
    {
        foreach (var row in Captions(lines))
        {
            var box = row.Select(w => w.Bounds).Aggregate(Rectangle.Union);
            if (scale > 1)
                box = Rectangle.FromLTRB(box.Left / scale, box.Top / scale,
                    (box.Right + scale - 1) / scale, (box.Bottom + scale - 1) / scale);
            // A clipped first or last word can turn one valid name into another.
            if (box.Left < 2 || box.Top < 2 || box.Right > tile.Width - 2 || box.Bottom > tile.Height - 2)
                continue;
            var entry = resolve(String.Join(" ", row.Select(w => w.Text)));
            if (entry == null) continue;
            box.Offset(tile.Location);
            box.Inflate(2, 2);
            yield return new LootScreenHit(box, entry);
        }
    }

    private static bool SameLabel(Rectangle a, Rectangle b)
    {
        var overlap = Rectangle.Intersect(a, b);
        return overlap.Height * 2 > Math.Min(a.Height, b.Height) && overlap.Width * 2 > Math.Min(a.Width, b.Width);
    }

    // A shorter read may have missed the leading word. Preserve an explicit
    // prefix, but reject two different prefixes or two different bases.
    private static FilterEntry Agree(FilterEntry a, FilterEntry b)
    {
        if (a.Key != b.Key) return null;
        if (b.Variant == LootVariant.Unknown || b.Variant == LootVariant.Plain || a.Variant == b.Variant) return a;
        return a.Variant == LootVariant.Unknown || a.Variant == LootVariant.Plain ? b : null;
    }

    internal static LootScreenHit Reconcile(LootScreenHit hit, LootScreenHit[] hits, bool crop = false)
    {
        var entry = hit.Entry;
        foreach (var other in hits)
        {
            if (other == hit || !other.Bounds.IntersectsWith(hit.Bounds)) continue;
            // Even the edge of a different label inside a hand-drawn crop
            // makes the selection ambiguous.
            if (crop && other.Entry.Key != entry.Key) return null;
            if (!SameLabel(hit.Bounds, other.Bounds)) continue;
            entry = Agree(entry, other.Entry);
            if (entry == null) return null;
        }
        return entry == hit.Entry ? hit : new LootScreenHit(hit.Bounds, entry);
    }

    internal static LootScreenHit[] Merge(IEnumerable<LootScreenHit> detections)
    {
        var hits = detections.ToArray();
        var result = new List<LootScreenHit>();
        foreach (var hit in hits)
        {
            // The full bordered box comes before the word rectangle.
            if (result.Any(h => SameLabel(h.Bounds, hit.Bounds))) continue;
            var match = Reconcile(hit, hits);
            if (match != null) result.Add(match);
        }
        return result.OrderBy(h => h.Bounds.Top).ThenBy(h => h.Bounds.Left).ToArray();
    }

    private static async Task<VendorOcrLine[]> ReadAreaAsync(Bitmap frame, Rectangle area, double scale)
    {
        if (scale == 1 && area.Size == frame.Size)
            return await VendorOcr.ReadAsync(frame, true).ConfigureAwait(false);
        int width = Math.Max(1, (int)Math.Round(area.Width * scale));
        int height = Math.Max(1, (int)Math.Round(area.Height * scale));
        using (var crop = new Bitmap(width, height, PixelFormat.Format24bppRgb))
        {
            using (var g = Graphics.FromImage(crop))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(frame, new Rectangle(0, 0, width, height), area, GraphicsUnit.Pixel);
            }
            return await VendorOcr.ReadAsync(crop, true).ConfigureAwait(false);
        }
    }

    internal static async Task<FilterEntry> ReadRegionAsync(Bitmap frame, Rectangle area,
        FilterEntry[] entries, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (area.Width < 12 || area.Height < 8 || !new Rectangle(Point.Empty, frame.Size).Contains(area))
            return null;
        var resolve = LootLabelMatch.Resolver(entries, true);
        // A tight hand-drawn box may contain the ink only. Enlarge small
        // lettering before trying the padded ground-caption treatment.
        double scale = Math.Min(4, Math.Max(1, 60d / area.Height));
        scale = Math.Min(scale, 3200d / Math.Max(area.Width, area.Height));
        var lines = await ReadAreaAsync(frame, area, scale).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var captions = Captions(lines);
        if (captions.Count > 1) return null;
        var entry = captions.Count == 1 ? resolve(String.Join(" ", captions[0].Select(w => w.Text))) : null;
        if (entry != null && !entry.Gear) return entry;
        var text = await GroundOcr.ReadAsync(frame, new[] { area }).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var ground = resolve(text[0]);
        return entry == null ? ground : ground == null ? entry : Agree(entry, ground);
    }
}
