using System;
using System.Collections.Specialized;
using System.Drawing;
using System.Linq;

internal static class RitualCopyTest
{
    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("Ritual verification. " + reason);
    }

    private static Poe2ClipboardItem Parse(string text)
    {
        Poe2ClipboardItem copy;
        Check(Poe2ClipboardItem.TryParse(text, out copy), "Invalid test item.");
        return copy;
    }

    private static ExpeditionResult Reward(Rectangle area, string name = "Check item", bool verify = true)
    {
        var item = new RitualItem { Name = name, Verify = verify, Quantity = verify ? 0 : 1 };
        return item.Result(new ExpeditionRow(area, name, item));
    }

    // Model the five badges in C4:D6 plus the separate stack directly below.
    private static readonly Rectangle Board = new Rectangle(98, 155, 495, 412);
    private static readonly Point Pointer = new Point(216, 386);
    private static readonly Rectangle Sword = Rectangle.FromLTRB(181, 279, 263, 402);

    private static ExpeditionResult[] Fragments()
    {
        var pieces = new[] { new Point(245, 299), new Point(202, 340), new Point(244, 340),
            new Point(202, 383), new Point(244, 383) };
        return pieces.Select(p => Reward(RitualItem.CellAt(Board, p, 10)))
            .Concat(new[] { Reward(RitualItem.CellAt(Board, new Point(201, 420), 10), "Exalted Orb", false) }).ToArray();
    }

    internal static void Replay(string path)
    {
        using (var image = new Bitmap(path))
        using (var patch = image.Clone(Board, image.PixelFormat))
        {
            var grid = new RitualGrid { Bounds = Board, Items = Fragments().Select(r => r.Row.Bounds).ToArray() };
            RitualVisibilityTest.TestCapture(image, grid);
            VerifySword(RitualGrid.HoveredItem(patch, Board, Pointer));
            Console.WriteLine("Ritual screenshot. One verified C4:D6 reward, adjacent stack preserved, closed panel rejected.");
        }
    }

    private static void VerifySword(Rectangle hover)
    {
        var scanned = Fragments();
        var slot = scanned.Single(r => r.Row.Bounds.Contains(Pointer)).Row.Bounds;
        var watch = new SlotCopyWatch();
        watch.Arm(31, false);
        watch.Poll(31, slot, false, false, CopySource.Unknown);
        var signal = watch.Poll(32, slot, false, false, CopySource.Unknown);
        Check(signal == CopySignal.Unattributed && SlotCopyWatch.Accepts(32, 32, signal) &&
            !SlotCopyWatch.Accepts(32, 33, signal), "Only the fresh clipboard revision is eligible.");
        var weapon = Parse("Item Class: One Hand Swords\r\nRarity: Unique\r\nRedbeak\r\nEzomyte One Hand Sword\r\n--------\r\nItem Level: 82");
        Check(hover == Sword && RitualItem.CopyProblem(Board, scanned, Pointer, hover, weapon) == null,
            "A valid ownerless equipment copy required a known stash stack.");
        foreach (var point in new[] { Pointer, new Point(191, 289) })
        {
            var rows = RitualItem.ApplyCopy(Board, scanned, point, weapon, 10, hover);
            Check(rows.Length == 2 && rows[0] == scanned[5].Row && rows[1].Bounds == hover &&
                rows[1].Ritual.Slot == "C4" && rows[1].Ritual.Confirmed && rows[1].Ritual.Fallback() == "UniqueWeapons",
                "Failed to group a multi-cell item or changed another reward.");
            var market = new ExpeditionPricing("Test", rows);
            var stamp = MarketStamp.Read(new NameValueCollection { { "Age", "0" } }, DateTime.UtcNow);
            market.Add(weapon.Name, 11m, "Scout", stamp);
            market.Add("Exalted Orb", 1m, "Scout", stamp);
            var priced = market.Evaluate();
            Check(priced.Single(r => r.Row.Bounds == hover).Total == 11m && priced.All(r => !r.Row.Ritual.Verify),
                "A verified unique did not receive its own quote.");
            Check(!RitualItem.UncertainHover(Board, priced, point, hover), "Replaced an already checked reward.");
        }
    }

    internal static void Run()
    {
        VerifySword(Sword);
        var rows = Fragments();
        var currency = Parse("Item Class: Stackable Currency\nRarity: Currency\nDivine Orb\n--------\nStack Size: 2/10");
        var rare = Parse("Item Class: One Hand Swords\nRarity: Rare\nStorm Thirst\nShortsword\n--------\nItem Level: 82");
        Check(RitualItem.CopyProblem(Board, rows, Pointer, Sword, currency) != null &&
            RitualItem.CopyProblem(Board, rows, Pointer, Sword, rare) == null &&
            RitualItem.ApplyCopy(Board, rows, Pointer, rare, 10, Sword).Last().Ritual.Unpriced,
            "Accepted a stack over a weapon or priced random modifiers.");
        Check(!RitualItem.UncertainHover(Board, rows, Pointer, Rectangle.Empty) &&
            !RitualItem.UncertainHover(Board, rows, rows[5].Row.Bounds.Location, Sword) &&
            !RitualItem.UncertainHover(Board, rows, Board.Location, RitualItem.CellAt(Board, Board.Location, 10)) &&
            !RitualItem.UncertainHover(Board, rows, Pointer, Rectangle.Inflate(Sword, -1, -1)) &&
            !RitualItem.UncertainHover(Board, rows, Pointer, Rectangle.Union(Sword, rows[5].Row.Bounds)),
            "Unhighlighted, unrelated, partial or conflicting cells should be ignored.");
        var single = rows[3].Row.Bounds;
        rows[3] = Reward(single, "Divine Orb");
        Check(RitualItem.CopyProblem(Board, rows, Pointer, single, currency) == null &&
            RitualItem.ApplyCopy(Board, rows, Pointer, currency, 10, single)[3].Ritual.Quantity == 2,
            "Valid single reward lost its stack count.");
        var incomplete = Parse("Item Class: Stackable Currency\nRarity: Currency\nDivine Orb");
        Check(RitualItem.CopyProblem(Board, rows, Pointer, single, incomplete) != null, "Accepted incomplete item text.");
        rows[3].Row.Ritual.Name = "Exalted Orb";
        Check(RitualItem.CopyProblem(Board, rows, Pointer, single, currency) != null, "Replaced a different known item.");
        rows[3].Row.Ritual.Name = "Check item";
        var sword = Parse("Item Class: One Hand Swords\nRarity: Unique\nRedbeak\nShortsword\n--------\nItem Level: 82");
        Check(RitualItem.CopyProblem(Board, rows, Pointer, single, sword) != null, "Wrong unique footprint accepted.");
    }
}
