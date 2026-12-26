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
        string family;
        return !entry.Gear ? entry.Category : Types.TryGetValue(entry.Name, out family) ? family : "Other gear";
    }

    internal static string PastedName(string text, IEnumerable<FilterEntry> items)
    {
        Poe2ClipboardItem item;
        if (!Poe2ClipboardItem.TryParse(text, out item)) return null;
        if (item.IsUncutGem && item.GemLevel.HasValue)
            return item.BaseType + " (Level " + item.GemLevel.Value + ")";
        // Magic items may have a prefix, suffix or both around the actual base.
        if (item.Rarity.Equals("Magic", StringComparison.OrdinalIgnoreCase))
        {
            string heading = " " + item.BaseType + " ";
            var match = items.Where(e => e.Gear && heading.IndexOf(" " + e.Name + " ",
                StringComparison.OrdinalIgnoreCase) >= 0).OrderByDescending(e => e.Name.Length).FirstOrDefault();
            if (match != null) return match.Name;
        }
        return item.BaseType;
    }
}
