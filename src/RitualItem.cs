using System;
using System.Drawing;
using System.Linq;

// A reward occupies one grid rectangle, even when its art is shared with
// another reward on the same board. Never merge duplicate stacks.
internal sealed class RitualItem
{
    public string Name, BaseType, Category, Slot, CopiedRarity;
    public int Quantity;
    public bool Confirmed, Verify, Unpriced;

    // Scout indexes both charms and flasks under "flask". Their listing
    // feeds are different, including when the name came from a copied item.
    public bool IsCharm
    {
        get { return Category == "charm" || (!String.IsNullOrWhiteSpace(BaseType) &&
            BaseType.EndsWith(" Charm", StringComparison.OrdinalIgnoreCase)); }
    }

    public static bool Upgraded(string type)
    {
        return !String.IsNullOrEmpty(type) && (type.StartsWith("Runemastered ", StringComparison.OrdinalIgnoreCase)
            || type.StartsWith("Runeforged ", StringComparison.OrdinalIgnoreCase));
    }

    public static ExpeditionRow[] Read(Bitmap capture, RitualGrid grid)
    {
        var rows = new ExpeditionRow[grid.Items.Length];
        for (int i = 0; i < rows.Length; i++)
        {
            var area = grid.Items[i];
            int w = (int)Math.Round(area.Width * 12.0 / grid.Bounds.Width);
            int h = (int)Math.Round(area.Height * (double)grid.RowCount / grid.Bounds.Height);
            int column = (int)Math.Round((area.Left - grid.Bounds.Left) * 12.0 / grid.Bounds.Width);
            int row = (int)Math.Round((area.Top - grid.Bounds.Top) * (double)grid.RowCount / grid.Bounds.Height);
            var item = new RitualItem { Slot = ((char)('A' + column)).ToString() + (row + 1),
                Name = "Check item", Verify = true };
            var icon = RitualIcons.Identify(capture, area, w, h);
            if (icon != null)
            {
                item.Name = icon.Name;
                item.BaseType = icon.BaseType;
                item.Unpriced = Upgraded(icon.BaseType);
                item.Category = icon.Category;
                // Individual gear and cut gems do not have a stack count.
                bool count = w == 1 && h == 1 && String.IsNullOrEmpty(icon.BaseType)
                    && icon.Category != "lineagesupportgems" && icon.Category != "uncutgems"
                    && icon.Category != "waystones";
                item.Quantity = count ? RitualStack.Read(capture, area) : 1;
                item.Verify = item.Quantity <= 0;
            }
            rows[i] = new ExpeditionRow(area, item.Name, item);
        }
        return rows;
    }

    public ExpeditionResult Result(ExpeditionRow row)
    {
        return new ExpeditionResult { Row = row, Name = Name, Quantity = Quantity,
            Source = Verify ? "Verify" : "No price" };
    }

    // Only called for a fresh copy made by the player while pointing to this slot.
    public static ExpeditionRow Confirm(ExpeditionRow row, Poe2ClipboardItem copy)
    {
        if (row.Ritual == null || copy == null)
            return null;
        bool unique = copy.IsUnique && !copy.HasUnidentifiedFlag;
        bool unpriced = copy.HasUnidentifiedFlag || copy.HasCorruptionFlag || Upgraded(copy.BaseType) ||
            copy.Flags.Any(f => String.Equals(f, "Mirrored", StringComparison.OrdinalIgnoreCase)) ||
            copy.Rarity.Equals("Rare", StringComparison.OrdinalIgnoreCase) ||
            copy.Rarity.Equals("Magic", StringComparison.OrdinalIgnoreCase) ||
            (copy.IsUncutGem && !copy.GemLevel.HasValue);
        string name = unique ? copy.Name : copy.BaseType;
        if (copy.IsUncutGem && copy.GemLevel.HasValue)
            name += " (Level " + copy.GemLevel.Value + ")";
        string category = name.Equals(row.Ritual.Name, StringComparison.OrdinalIgnoreCase)
            ? row.Ritual.Category : null;
        if (unique && (String.IsNullOrEmpty(category) || copy.ItemClass.Equals("Charms", StringComparison.OrdinalIgnoreCase)))
            category = UniqueCategory(copy.ItemClass);
        var item = new RitualItem {
            Name = name, Slot = row.Ritual.Slot, Quantity = copy.StackCount,
            BaseType = unique ? copy.BaseType : null, Confirmed = true,
            Category = category, Unpriced = unpriced, CopiedRarity = copy.Rarity
        };
        return new ExpeditionRow(row.Bounds, name, item);
    }

    // Invert the same nearest-pixel rounding as the board's seams.
    internal static Rectangle CellAt(Rectangle board, Point point, int rowCount)
    {
        int x, y;
        return CellAt(board, point, rowCount, out x, out y);
    }

    private static Rectangle CellAt(Rectangle board, Point point, int rowCount, out int x, out int y)
    {
        x = y = 0;
        if (rowCount < 1 || !board.Contains(point)) return Rectangle.Empty;
        x = ((point.X - board.Left) * 12 + 5) / board.Width;
        y = ((point.Y - board.Top) * rowCount + (rowCount - 1) / 2) / board.Height;
        return Rectangle.FromLTRB(board.Left + (x * board.Width + 6) / 12,
            board.Top + (y * board.Height + rowCount / 2) / rowCount, board.Left + ((x + 1) * board.Width + 6) / 12,
            board.Top + ((y + 1) * board.Height + rowCount / 2) / rowCount);
    }

    // Unlike fixed stash slots, a Ritual cell has no predetermined name.
    // Require a live highlight over at least one uncertain badge before
    // reading a change with neither a shortcut nor a known clipboard owner.
    internal static bool UncertainHover(Rectangle board, ExpeditionResult[] scanned, Point point, Rectangle hover)
    {
        if (!board.Contains(hover) || !hover.Contains(point)) return false;
        bool found = false;
        foreach (var result in scanned)
        {
            var row = result.Row;
            if (!row.Bounds.IntersectsWith(hover)) continue;
            if (!hover.Contains(row.Bounds) || row.Ritual == null || !row.Ritual.Verify || row.Ritual.Confirmed)
                return false;
            found = true;
        }
        return found;
    }

    internal static string CopyProblem(Rectangle board, ExpeditionResult[] scanned, Point point,
        Rectangle hover, Poe2ClipboardItem copy)
    {
        if (!UncertainHover(board, scanned, point, hover))
            return "Keep the pointer over one highlighted Ritual reward marked for verification.";
        if (copy == null || !copy.RawText.Contains("--------"))
            return "No complete Ritual item text.";
        int width = (int)Math.Round(hover.Width * 12.0 / board.Width);
        int height = (int)Math.Round(hover.Height * 10.0 / board.Height);
        bool single = width == 1 && height == 1;
        foreach (var result in scanned)
        {
            if (!hover.Contains(result.Row.Bounds)) continue;
            var name = result.Row.Ritual.Name;
            if (!String.IsNullOrEmpty(name) && name != "Check item" &&
                !String.Equals(copy.SearchTerm, name, StringComparison.OrdinalIgnoreCase))
                return "Copied item does not match the recognized Ritual reward.";
        }
        if (copy.Rarity.Equals("Currency", StringComparison.OrdinalIgnoreCase))
            return single && copy.Name == copy.BaseType && (copy.HasStackSize || copy.IsUncutGem && copy.GemLevel.HasValue)
                ? null : "Expected a single Ritual slot with a readable stack size or gem level.";
        if (copy.Rarity.Equals("Gem", StringComparison.OrdinalIgnoreCase))
            return single && copy.ItemClass.Length > 0 ? null : "Gem does not match this Ritual reward.";
        if (copy.HasStackSize || (copy.ItemClass.Length == 0 && copy.ItemLevel.Length == 0) ||
            !(copy.IsUnique || copy.Rarity.Equals("Rare", StringComparison.OrdinalIgnoreCase) ||
              copy.Rarity.Equals("Magic", StringComparison.OrdinalIgnoreCase) ||
              copy.Rarity.Equals("Normal", StringComparison.OrdinalIgnoreCase)))
            return "Unrecognized Ritual item format.";
        if (copy.IsUnique && !copy.HasUnidentifiedFlag &&
            (copy.Name == copy.BaseType || !RitualIcons.FitsUnique(copy.Name, width, height)))
            return "Copied unique does not match the highlighted Ritual item size.";
        return null;
    }

    // A missed visual match must not prevent manual verification. Only an
    // explicit, successful item copy can add a new marker to the board.
    internal static ExpeditionRow[] ApplyCopy(Rectangle board, ExpeditionResult[] scanned, Point point,
        Poe2ClipboardItem copy, int rowCount = 10, Rectangle hover = default(Rectangle))
    {
        if (copy == null || rowCount < 1 || !board.Contains(point))
            return null;
        int index = Array.FindIndex(scanned, r => r.Row.Bounds.Contains(point));
        // One equipment icon can be split into several apparent items. Only
        // combine uncertain pieces wholly inside one highlighted rectangle.
        if (rowCount == 10 && !hover.IsEmpty && (index < 0 || scanned[index].Row.Bounds != hover) &&
            UncertainHover(board, scanned, point, hover) && !copy.HasStackSize &&
            !copy.Rarity.Equals("Currency", StringComparison.OrdinalIgnoreCase) &&
            !copy.Rarity.Equals("Gem", StringComparison.OrdinalIgnoreCase))
        {
            int x, y;
            CellAt(board, hover.Location, rowCount, out x, out y);
            var whole = new RitualItem { Slot = ((char)('A' + x)).ToString() + (y + 1), Verify = true };
            var confirmed = Confirm(new ExpeditionRow(hover, "", whole), copy);
            return scanned.Where(r => !hover.Contains(r.Row.Bounds)).Select(r => r.Row)
                .Concat(new[] { confirmed }).ToArray();
        }
        var rows = new ExpeditionRow[scanned.Length + (index < 0 ? 1 : 0)];
        for (int i = 0; i < scanned.Length; i++)
            rows[i] = scanned[i].Row;
        if (index < 0)
        {
            int x, y;
            var cell = CellAt(board, point, rowCount, out x, out y);
            if (!cell.Contains(point) || Array.Exists(scanned, r => r.Row.Bounds.IntersectsWith(cell)))
                return null;
            index = scanned.Length;
            var blank = new RitualItem { Slot = ((char)('A' + x)).ToString() + (y + 1), Verify = true };
            rows[index] = new ExpeditionRow(cell, "", blank);
        }
        rows[index] = Confirm(rows[index], copy);
        return rows[index] == null ? null : rows;
    }

    private static string UniqueCategory(string itemClass)
    {
        switch (itemClass.ToLowerInvariant())
        {
            case "amulets": case "belts": case "rings": case "quivers": return "accessory";
            case "body armours": case "gloves": case "boots": case "helmets":
            case "shields": case "bucklers": case "foci": return "armour";
            case "jewels": return "jewel";
            case "charms": return "charm";
            case "life flasks": case "mana flasks": return "flask";
            default: return "weapon";
        }
    }

    internal string Fallback()
    {
        if (IsCharm) return "UniqueCharms";
        // A copy can supply the first readable name for a slot. Reuse the
        // exact commodity catalogue when the icon supplied no category.
        string category = Category;
        if (String.IsNullOrEmpty(category))
        {
            var known = GroundLoot.Parse(Name, Rectangle.Empty, 0);
            if (known != null) category = known.Ritual.Category;
        }
        switch (category)
        {
            case "accessory": return "UniqueAccessories";
            case "armour": return "UniqueArmours";
            case "jewel": return "UniqueJewels";
            case "weapon": return "UniqueWeapons";
            case "flask": return "UniqueFlasks";
            case "charm": return "UniqueCharms";
            case "sanctum": return "UniqueSanctumRelics";
            // Scout groups some items by their encounter. The exchange
            // instead splits the same stash page across several feeds.
            case "ritual":
                string ritual = ExpeditionPricing.Key(Name);
                if (ritual == "headoftheking" || ritual == "calloftheshadows") return "Fragments";
                if (ritual == "raventouchedshard") return "SoulCores";
                if (ritual.StartsWith("idolof") || ritual.EndsWith("idol")) return "Idols";
                return "Ritual";
            case "ultimatum": return "SoulCores";
            case "vaal": return Name != null && Name.IndexOf("Soul Core of ", StringComparison.OrdinalIgnoreCase) >= 0
                ? "SoulCores" : "Currency";
            case "incursion": return Name != null && Name.EndsWith(" Thesis", StringComparison.OrdinalIgnoreCase)
                ? "SoulCores" : "Currency";
            case "currency": return "Currency";
            case "essences": return "Essences";
            case "fragments":
                string fragment = ExpeditionPricing.Key(Name);
                return fragment == "breachstone" || fragment == "breachsplinter" ? "Breach" : "Fragments";
            case "vaultkeys": return "Fragments";
            case "abyss": return "Abyss";
            case "breach": return "Breach";
            case "delirium": return "Delirium";
            case "uncutgems": return "UncutGems";
            case "lineagesupportgems": return "LineageSupportGems";
            case "runes": return "Runes";
            case "verisium": return "Verisium";
            case "forgemarks": return "Forgemarks";
            case "idol": return "Idols";
            default: return ExpeditionPricing.ExchangeCategory(Name);
        }
    }
}
