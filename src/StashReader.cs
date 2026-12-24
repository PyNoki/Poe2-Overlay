using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

// Fixed storage positions disambiguate tiers with identical artwork.
// Crafting and upgrade trays are separate from the storage slots.
internal static class StashReader
{
    private static readonly string[] Families = {
        "Desert", "Glacial", "Storm", "Iron", "Body", "Mind", "Rebirth", "Inspiration",
        "Stone", "Robust", "Adept", "Resolve", "Ward", "Charging"
    };
    private static readonly string[] Tiers = { "Lesser ", "", "Greater " };
    private static readonly string[] OrbTiers = { "", "Greater ", "Perfect " };
    private static readonly string[] OrbTypes = {
        "Orb of Transmutation", "Orb of Augmentation", "Regal Orb", "Exalted Orb", "Chaos Orb"
    };
    private static readonly string[] Currency = {
        "Orb of Alchemy", "Vaal Orb", "Orb of Annulment", "Orb of Chance", "Fracturing Orb",
        "Divine Orb", "Mirror of Kalandra", "Hinekora's Lock", "Lesser Jeweller's Orb",
        "Greater Jeweller's Orb", "Perfect Jeweller's Orb", "Artificer's Orb", "Arcanist's Etcher",
        "Armourer's Scrap", "Blacksmith's Whetstone", "Glassblower's Bauble", "Gemcutter's Prism",
        "Scroll of Wisdom", "Transmutation Shard", "Regal Shard", "Chance Shard", "Artificer's Shard"
    };
    private static readonly string[] EssenceTiers = { "Lesser ", "", "Greater ", "Perfect " };
    private static readonly string[] EssenceTypes = {
        "the Body", "the Mind", "Enhancement", "Flames", "Insulation", "Ice", "Thawing", "Electricity",
        "Grounding", "Ruin", "Command", "Abrasion", "Sorcery", "Haste", "Alacrity", "Seeking",
        "Battle", "the Infinite", "Opulence", "Hysteria", "Horror", "Delirium", "Insanity", "the Abyss", "the Breach"
    };
    private static readonly string[] Special = {
        "Greater Rune of Leadership", "Greater Rune of Tithing", "Greater Rune of Alacrity",
        "Greater Rune of Nobility", "Farrul's Rune of the Hunt", "Thane Myrk's Rune of Summer",
        "Lady Hestra's Rune of Winter",
        "Thane Leld's Rune of Spring", "Fenumus' Rune of Agony", "Thane Girt's Rune of Wildness",
        "Hedgewitch Assandra's Rune of Wisdom", "Saqawal's Rune of the Sky",
        "The Greatwolf's Rune of Willpower", "Craiceann's Rune of Recovery",
        "Craiceann's Rune of Warding", "Countess Seske's Rune of Archery",
        "Saqawal's Rune of Erosion", "Saqawal's Rune of Memory", "The Greatwolf's Rune of Claws",
        "Courtesan Mannan's Rune of Cruelty", "Thane Grannell's Rune of Mastery",
        "Fenumus' Rune of Spinning", "Fenumus' Rune of Draining", "Farrul's Rune of Grace",
        "Farrul's Rune of the Chase"
    };

    internal static string NameAt(int index, string kind = "Runes")
    {
        if (SpecialStashCatalog.Supports(kind)) return SpecialStashCatalog.NameAt(index, kind);
        if (kind == "Currency")
            return index < 15 ? OrbTiers[index % 3] + OrbTypes[index / 3] :
                index < 37 ? Currency[index-15] : null;
        if (kind == "Essence")
            return index < 76 ? EssenceTiers[index % 4] + "Essence of " + EssenceTypes[index / 4] :
                index < 82 ? "Essence of " + EssenceTypes[19 + index-76] : null;
        int common = Families.Length * 3;
        return index < common ? Tiers[index % 3] + Families[index / 3] + " Rune" : Special[index - common];
    }

    private static string Slot(int index, string kind)
    {
        if (kind == "Gem") return "G" + (index+1).ToString("00");
        if (kind == "Currency") return index >= 37 ? "F" + (index-36) : "C" + (index+1).ToString("00");
        if (kind == "Essence") return index >= 82 ? "F" + (index-81) : "E" + (index+1).ToString("00");
        if (SpecialStashCatalog.Supports(kind)) return (kind == "Catalysts" ? "B" : kind.Substring(0,1)) +
            (index+1).ToString("00");
        int[] sizes = { 9, 9, 9, 9, 6, 7, 9, 9 };
        int row = 0;
        while (index >= sizes[row]) index -= sizes[row++];
        return ((char)('A' + index)).ToString() + (row + 1);
    }

    private static bool Matches(Bitmap capture, Rectangle cell, string name, string category)
    {
        int border = (int)Math.Round(Math.Min(cell.Width, cell.Height) * 5.0 / 76);
        var area = Rectangle.Inflate(cell, -border, -border);
        if (RitualIcons.MatchesSlot(capture, area, name, category)) return true;
        // A fitted cell can straddle the neighbouring pixel on a scaled UI.
        int radius = Math.Max(1,(int)Math.Ceiling(cell.Width / 76.0)) + (category=="runes" ? 0 : 1);
        for (int step=1; step<=radius; step++)
        for (int y = -step; y <= step; y++)
            for (int x = -step; x <= step; x++)
            {
                if (Math.Max(Math.Abs(x),Math.Abs(y)) != step) continue;
                Rectangle shifted = area;
                shifted.Offset(x, y);
                if (RitualIcons.MatchesSlot(capture, shifted, name, category)) return true;
            }
        return false;
    }

    internal static ExpeditionRow[] Read(Bitmap capture, StashGrid grid)
    {
        bool gems = grid.Kind=="Gem";
        bool special = SpecialStashCatalog.Supports(grid.Kind);
        int expected = gems ? grid.GemNames.Length : grid.Kind=="Currency" ? 51 :
            grid.Kind=="Essence" ? 86 : special ? SpecialStashCatalog.Count(grid.Kind) :
            grid.Kind=="Runes" ? 3 * Families.Length + Special.Length : -1;
        if (grid.Cells.Length != expected) throw new ArgumentException("Unrecognized stash layout.");
        var results = new List<ExpeditionRow>();
        for (int i = 0; i < grid.Cells.Length; i++)
        {
            var cell = grid.Cells[i];
            int count = gems ? 1 : StashStack.Read(capture, cell, grid.Kind!="Runes",
                special ? grid.Cells[0].Width : 0, grid.Kind=="Omens");
            if (count == 0) continue;
            string category = gems ? "uncutgems" : grid.Kind=="Currency" ? "currency" :
                grid.Kind=="Essence" ? "essences" : "runes";
            string name = gems ? grid.GemNames[i] : NameAt(i,grid.Kind);
            if (special)
                name = SpecialStashCatalog.Recognize(capture, cell, i, grid.Kind, out category);
            else if (!gems && name==null)
            {
                // Free storage can contain different items each time. Require
                // an unambiguous icon, independent of the cell's position.
                int inset=(int)Math.Round(Math.Min(cell.Width,cell.Height)*5.0/76);
                var icon=RitualIcons.Identify(capture,Rectangle.Inflate(cell,-inset,-inset),1,1);
                if (icon!=null && String.IsNullOrEmpty(icon.BaseType) && GroundLoot.Parse(icon.Name,cell,1)!=null)
                {
                    name=icon.Name;
                    category=icon.Category;
                }
            }
            else if (!gems && !Matches(capture,cell,name,category)) name=null;
            bool match = !String.IsNullOrEmpty(name);
            var item = new RitualItem {
                Slot = Slot(i,grid.Kind), Name = match ? name : gems ? "Check gem" : "Check item", Category = category,
                Quantity = Math.Max(0, count), Verify = count < 1 || !match
            };
            results.Add(new ExpeditionRow(cell, item.Name, item));
        }
        return results.ToArray();
    }

    // A clipboard change without a key event or an owner needs an independent
    // identity from the stash. Never insert a missed row or overwrite a price.
    internal static string ExpectedCopyName(StashGrid grid, ExpeditionResult[] scanned, Rectangle slot)
    {
        if (grid == null || grid.Cells == null || scanned == null || slot.IsEmpty ||
            (grid.Kind != "Currency" && grid.Kind != "Essence" && grid.Kind != "Runes" &&
            !SpecialStashCatalog.Supports(grid.Kind))) return null;
        int index = Array.IndexOf(grid.Cells, slot);
        if (index < 0 || (grid.Kind == "Runes" && index >= Families.Length * 3 + Special.Length)) return null;
        var result = Array.Find(scanned, r => r.Row.Bounds == slot);
        var item = result == null ? null : result.Row.Ritual;
        if (item == null || !item.Verify || item.Confirmed) return null;
        string fixedName = NameAt(index, grid.Kind);
        if (fixedName != null) return fixedName;
        // In a flexible slot, the icon must have identified the item already.
        return String.IsNullOrWhiteSpace(item.Name) || item.Name == "Check item" ? null : item.Name;
    }

    internal static string StackCopyProblem(string expected, Poe2ClipboardItem copy)
    {
        if (String.IsNullOrEmpty(expected) || copy == null || copy.Name != copy.BaseType ||
            !String.Equals(copy.BaseType, expected, StringComparison.OrdinalIgnoreCase))
            return "Copied item or tier does not match the uncertain slot.";
        if (!String.Equals(copy.Rarity, "Currency", StringComparison.OrdinalIgnoreCase) || !copy.HasStackSize)
            return "Expected a currency item with a readable stack size.";
        return null;
    }

    internal static ExpeditionRow[] ApplyCopy(StashGrid grid, ExpeditionResult[] scanned, Point point,
        Poe2ClipboardItem copy)
    {
        if (copy == null || copy.StackCount <= 0 || String.IsNullOrWhiteSpace(copy.BaseType) ||
            (grid.Kind=="Runes" && copy.BaseType.IndexOf("Rune", StringComparison.OrdinalIgnoreCase) < 0))
            return null;
        int slot = Array.FindIndex(grid.Cells, cell => cell.Contains(point));
        if (slot < 0) return null;
        // These pages have no flexible storage. A late copy from another
        // slot must not change the tier or put the same stack in two places.
        if (SpecialStashCatalog.Supports(grid.Kind))
        {
            string expected = NameAt(slot, grid.Kind);
            if (expected == null || copy.Name != copy.BaseType ||
                ExpeditionPricing.Key(expected) != ExpeditionPricing.Key(copy.BaseType)) return null;
            // A copy without a stack size normally defaults to one. Allow
            // this only for individual fragments, never a stack of currency.
            if (!copy.HasStackSize)
            {
                bool single = expected == "Call of the Shadows" ||
                    (SpecialStashCatalog.CategoryAt(slot, grid.Kind) == "fragments" &&
                    !expected.EndsWith("Splinter", StringComparison.Ordinal));
                if (!single || scanned.Any(r => r.Row.Bounds == grid.Cells[slot] && r.Quantity > 1)) return null;
            }
        }
        Rectangle bounds = grid.Cells[slot];
        var previous = new ExpeditionRow(bounds, "", new RitualItem { Slot = Slot(slot,grid.Kind) });
        var confirmed = RitualItem.Confirm(previous, copy);
        if (confirmed == null || confirmed.Ritual.Unpriced) return null;
        if (grid.Kind=="Gem" && !copy.IsUncutGem)
        {
            confirmed.Ritual.Unpriced=true;
            confirmed.Ritual.Quantity=1;
        }
        else
        {
            var known=GroundLoot.Parse(confirmed.Ritual.Name,bounds,1);
            if (known==null) return null;
            confirmed.Ritual.Category=known.Ritual.Category;
        }
        return scanned.Select(r => r.Row).Where(r => r.Bounds != bounds)
            .Concat(new[] { confirmed }).ToArray();
    }
}

internal sealed class StashValue
{
    public readonly int Stacks, Stale, Verify, Missing;
    public readonly ExpeditionResult[] Priced;
    public readonly decimal? Total, Divines;
    public readonly long Quantity;

    public StashValue(ExpeditionResult[] rows)
    {
        Stacks = rows.Length;
        Priced = rows.Where(r => r.Total.HasValue && !r.Stale && !r.Row.Ritual.Verify)
            .OrderByDescending(r => r.Total).ToArray();
        Stale = rows.Count(r => r.Stale);
        Verify = rows.Count(r => r.Row.Ritual.Verify);
        Missing = Stacks - Stale - Verify - Priced.Length;
        Quantity = Priced.Sum(r => (long)r.Quantity);
        if (Priced.Length > 0)
        {
            Total = Priced.Sum(r => r.Total.Value);
            // One Exalted Orb has a fixed value and no conversion of its own.
            // Use a conversion from a current quote in the same scan.
            var rate=Priced.FirstOrDefault(r=>r.ExaltedPerDivine>0);
            if (rate!=null && Priced.All(r=>r.ExaltedPerDivine>0 || r.Source=="Exchange unit"))
                Divines = Priced.Sum(r => r.Total.Value / (r.ExaltedPerDivine ?? rate.ExaltedPerDivine.Value));
        }
        else if (Stacks == 0) Total = 0m;
    }

    public bool Partial { get { return Priced.Length < Stacks; } }

    // Aggregate identical fresh gems for the summary only. Keep the original
    // one-per-cell rows for clipboard checks, source details and expiry.
    internal ExpeditionResult[] GemGroups()
    {
        return Priced.GroupBy(r => r.Name).Select(group => {
            var first = group.First();
            decimal total = group.Sum(r => r.Total.Value);
            var rate = first.ExaltedPerDivine;
            return new ExpeditionResult { Row = first.Row, Name = group.Key, Total = total,
                Quantity = group.Sum(r => r.Quantity),
                DivineTotal = rate >= 1 && total >= rate ? total / rate : null };
        }).OrderByDescending(r => r.Total).ToArray();
    }

    public string Display
    {
        get { return !Total.HasValue ? "No fresh prices" : Total > 0 && Total < .01m
            ? "<0.01 ex" : Total.Value.ToString("#,0.##") + " ex"; }
    }
}
