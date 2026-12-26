using System;
using System.Drawing;
using System.Linq;
using System.Threading;

// Replay the geometry returned by Windows OCR without requiring a language
// pack, a desktop capture or stable OCR output across Windows builds.
internal static class LootScreenReaderTest
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Loot screen reader: " + message);
    }

    private static VendorOcrLine Line(params VendorOcrWord[] words)
    {
        return new VendorOcrLine(String.Join(" ", words.Select(w => w.Text)),
            words.Select(w => w.Bounds).Aggregate(Rectangle.Union), words);
    }

    internal static void Run()
    {
        var centered = new Size(1000, 500);
        var word = new Rectangle(600, 240, 80, 20);
        Check(VendorOcr.RestorePosition(word, centered, 0) == word &&
            VendorOcr.RestorePosition(word, centered, 90) == new Rectangle(460, 380, 80, 20) &&
            VendorOcr.RestorePosition(word, centered, -90) == new Rectangle(460, 100, 80, 20),
            "restore OCR word locations around the image center in both directions");
        var first = VendorOcr.RestorePosition(new Rectangle(89, 257, 34, 21), new Size(2093, 902), 9);
        Check(first.Contains(145, 130), "rotated OCR results point to the actual drop, not an empty patch");
        var orb = new FilterEntry { Name = "Chaos Orb", Key = "Chaos Orb", Stackable = true };
        var greater = new FilterEntry { Name = "Greater Chaos Orb", Key = "Greater Chaos Orb", Stackable = true };
        var entries = new[] { orb, greater };
        var lines = new[] {
            Line(new VendorOcrWord("Greater", new Rectangle(12, 20, 67, 19))),
            Line(new VendorOcrWord("Chaos", new Rectangle(86, 21, 55, 17)),
                 new VendorOcrWord("Orb", new Rectangle(147, 19, 34, 19)),
                 new VendorOcrWord("2x", new Rectangle(282, 19, 17, 19)),
                 new VendorOcrWord("Chaos Orb", new Rectangle(305, 20, 96, 17))),
            Line(new VendorOcrWord("Chaos Orb", new Rectangle(29, 46, 95, 17))),
            Line(new VendorOcrWord("Chaos Orb", new Rectangle(0, 72, 95, 17))),
            Line(new VendorOcrWord("Find a Chaos Orb", new Rectangle(45, 98, 162, 17)))
        };
        var tile = new Rectangle(3130, 22, 500, 300);
        var hits = LootScreenReader.PlainHits(lines, tile, LootLabelMatch.Resolver(entries)).ToArray();
        Check(LootScreenReader.Captions(lines.Take(2).ToArray()).Count == 2,
            "detect two separate labels in the same dragged region");
        Check(hits.Length == 3 && hits[0].Entry == greater && hits[1].Entry == orb && hits[2].Entry == orb,
            "combine word fragments, keep distinct neighboring drops and reject clipped names or UI text");
        Check(hits[0].Bounds.Contains(3160, 48) && hits.All(h => tile.Contains(h.Bounds)),
            "translate each hit into capture coordinates");
        var scaled = LootScreenReader.PlainHits(lines, tile, LootLabelMatch.Resolver(entries), 2).ToArray();
        Check(scaled.Length == 3 && scaled[0].Bounds == new Rectangle(3134, 29, 89, 15),
            "map enlarged text back to the original pixels");
        var bordered = new LootScreenHit(new Rectangle(3135, 36, 184, 31), greater);
        var merged = LootScreenReader.Merge(new[] { bordered }.Concat(hits).Concat(hits));
        Check(merged.Length == 3 && merged[0] == bordered, "prefer one full label per drop across passes");
        var conflict = new LootScreenHit(bordered.Bounds, orb);
        Check(LootScreenReader.Merge(merged.Concat(new[] { conflict })).Length == 2,
            "conflicting reads of a single label must not select either item");
        var armour = new FilterEntry { Name = "Knight Armour", Key = "Gear:Knight Armour", Gear = true };
        var quality = LootLabelMatch.Resolver(new[] { armour }, true);
        var plain = new LootScreenHit(new Rectangle(20, 22, 242, 40), quality("Knight Armour"));
        var superior = new LootScreenHit(new Rectangle(27, 28, 230, 27), quality("Superior Knight Armour"));
        var exceptional = new LootScreenHit(superior.Bounds, quality("Exceptional Knight Armour"));
        var nearby = new LootScreenHit(new Rectangle(20, 65, 242, 40), exceptional.Entry);
        var gear = LootScreenReader.Merge(new[] { plain, superior, nearby });
        Check(gear.Length == 2 && gear[0].Bounds == plain.Bounds && gear[0].Entry.Variant == LootVariant.Superior &&
            gear[1].Entry.Variant == LootVariant.Exceptional &&
            LootScreenReader.Merge(new[] { superior, plain }).Single().Entry.Variant == LootVariant.Superior,
            "prefer explicit prefixes across passes, keeping neighboring variants separate");
        Check(LootScreenReader.Merge(new[] { plain, superior, exceptional }).Length == 0 &&
            LootScreenReader.Reconcile(superior, new[] { exceptional }, true) == null &&
            LootScreenReader.Reconcile(plain, new[] { superior }, true).Entry.Variant == LootVariant.Superior &&
            LootScreenReader.Reconcile(plain, new[] { new LootScreenHit(new Rectangle(260, 22, 100, 40), orb) }, true) == null,
            "scans and drags reject conflicting prefixes and preserve an unambiguous one");
        var size = new Size(7680, 4320);
        var tiles = LootScreenReader.Tiles(size).ToArray();
        Check(tiles.Any(t => t.Contains(new Rectangle(3750, 3970, 540, 45))) &&
            tiles.Any(t => t.Contains(7679, 4319)), "cover high resolution displays and both tile seams");
        var seam = new Rectangle(3400, 3590, 432, 52);
        Check(tiles.Count(t => t.Contains(seam) && LootScreenReader.InTile(seam, t, size)) == 1 &&
            !LootScreenReader.InTile(new Rectangle(3240, 300, 142, 40), tiles[1], size),
            "one owner per tile seam and no partial leading word on the adjacent tile");
        using (var frame = new Bitmap(100, 80))
        {
            Check(LootScreenReader.ReadRegionAsync(frame, new Rectangle(10, 10, 140, 40), entries,
                CancellationToken.None).GetAwaiter().GetResult() == null, "out-of-bounds selection");
            var cancelled = new CancellationToken(true);
            Check(LootScreenReader.ReadAsync(frame, entries, cancelled).IsCanceled &&
                LootScreenReader.ReadRegionAsync(frame, tile, entries, cancelled).IsCanceled,
                "cancel before any screen recognition");
        }
        Console.WriteLine("PASS  Screen label positions, word grouping, duplicate and conflict handling, capture bounds and cancellation.");
    }
}
