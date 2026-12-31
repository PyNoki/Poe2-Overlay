using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

// Use the same named equipment families as the offline crafting planner.
internal static class LootGear
{
    private sealed class Data { public Pool[] pools { get; set; } }
    private sealed class Pool { public string name { get; set; } public string[] bases { get; set; } }
    internal static readonly Dictionary<string, string> Types = ReadTypes();

    private static Dictionary<string, string> ReadTypes()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var json = new JavaScriptSerializer { MaxJsonLength = 16000000 };
        using (var stream = typeof(LootGear).Assembly.GetManifestResourceStream("CraftData.json"))
        using (var reader = new StreamReader(stream))
        {
            foreach (var pool in json.Deserialize<Data>(reader.ReadToEnd()).pools)
            {
                string family = pool.name.Split('(')[0].Trim();
                foreach (var name in pool.bases) result[name] = family;
            }
        }
        return result;
    }

    internal static string Family(FilterEntry entry)
    {
        entry = entry.Regular ?? entry;
        string family;
        return !entry.Gear && !entry.UniqueOnly ? entry.Category :
            Types.TryGetValue(entry.BaseName, out family) ? family : "Other gear";
    }

    internal static string VariantSummary(LootVariant variants)
    {
        switch (variants)
        {
            case LootVariant.Plain | LootVariant.Superior: return "Plain + Superior";
            case LootVariant.Superior | LootVariant.Exceptional: return "All but Plain";
            case LootVariant.Plain | LootVariant.Exceptional: return "All but Superior";
            default: return variants.ToString();
        }
    }

    // The first socket count above the family's ordinary limit.
    // Unknown and non-socketable families only use the quality check.
    internal static int ExceptionalSockets(FilterEntry entry)
    {
        switch (Family(entry))
        {
            case "Body Armours": case "Grasping Mail":
            case "Bows": case "Crossbows": case "Trarthan Cannon":
            case "Quarterstaves": case "Staves": case "Talismans": case "Traps":
            case "Two Hand Axes": case "Two Hand Maces": case "Two Hand Swords":
                return 3;
            case "Boots": case "Gloves": case "Helmets": case "Bucklers":
            case "Crest Shields": case "Foci": case "Targes": case "Tower Shields":
            case "Claws": case "Daggers": case "Flails": case "Spears": case "Sceptres": case "Wands":
            case "One Hand Axes": case "One Hand Maces": case "One Hand Swords":
                return 2;
            default: return 0;
        }
    }

    internal static string PastedName(string text, IEnumerable<FilterEntry> items)
    {
        Poe2ClipboardItem item;
        if (!Poe2ClipboardItem.TryParse(text, out item)) return null;
        if (item.IsUncutGem && item.GemLevel.HasValue)
            return item.BaseType + " (Level " + item.GemLevel.Value + ")";
        if (item.IsUnique)
        {
            var match = items.FirstOrDefault(e => e.SupportsUnique &&
                e.Name.Equals(item.BaseType, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match.UniqueVersion().Name;
        }
        // Magic items may have a prefix, suffix or both around the actual base.
        if (item.Rarity.Equals("Magic", StringComparison.OrdinalIgnoreCase))
        {
            string heading = " " + item.BaseType + " ";
            var match = items.Where(e => e.SupportsUnique && heading.IndexOf(" " + e.Name + " ",
                StringComparison.OrdinalIgnoreCase) >= 0).OrderByDescending(e => e.Name.Length).FirstOrDefault();
            if (match != null) return match.Name;
        }
        return item.BaseType;
    }
}
