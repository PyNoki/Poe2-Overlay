using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

// Only the bundled vocabulary and exact names in the selected game filter
// can establish a base type. A trade listing alone is not proof of one.
internal static class FilterCatalog
{
    // FilterBases.tsv is a snapshot of exact BaseType operands from a working
    // PoE2 filter, grouped using GroundItems.tsv. Columns: category, name,
    // stack support. It excludes partial matches, quests and ambiguous keys.
    private static readonly Regex SafeName = new Regex(@"\A[\p{L}0-9][\p{L}\p{M}0-9 '’(),-]{0,99}\z");
    private static readonly Regex Uncut = new Regex(@"\A(Uncut (?:Skill|Spirit|Support) Gem) \(Level ([1-9]|1[0-9]|20)\)\z");
    private static readonly Regex ExactList = new Regex(
        @"\A(BaseType|Class)[ \t]+==(?:[ \t]+""([^""\r\n]+)"")+\z");
    private static readonly Regex GearRarity = new Regex(
        @"\ARarity[ \t]+(?:(?:<=|==|=)[ \t]+)?(?:Normal|Magic|Rare)(?:[ \t]+(?:Normal|Magic|Rare))*\z");
    private static readonly HashSet<string> GearClasses = new HashSet<string>(StringComparer.Ordinal)
    {
        "Amulets", "Belts", "Body Armours", "Boots", "Bows", "Bucklers", "Charms",
        "Crest Shields", "Crossbows", "Daggers", "Foci", "Gloves", "Helmets", "Jewels",
        "Life Flasks", "Mana Flasks", "One Hand Maces", "One Hand Swords", "Quarterstaves",
        "Quivers", "Relics", "Rings", "Sceptres", "Shields", "Spears", "Staves", "Talismans",
        "Targes", "Tower Shields", "Traps", "Two Hand Maces", "Two Hand Swords", "Wands"
    };

    // Search and label aliases only. All titles on a base share one unique
    // rule, even when the drop is unidentified. https://poe2db.tw/us/Tablet
    private static readonly Dictionary<string, string[]> TabletTitles = new Dictionary<string, string[]>
    {
        { "Abyss Tablet", new[] { "Unforeseen Consequences" } },
        { "Breach Tablet", new[] { "Wraeclast Besieged" } },
        { "Delirium Tablet", new[] { "Clear Skies" } },
        { "Irradiated Tablet", new[] { "The Grand Project", "Visions of Paradise", "Mastered Domain", "Anoint in Blood" } },
        { "Overseer Tablet", new[] { "Season of the Hunt", "Cruel Hegemony" } },
        { "Ritual Tablet", new[] { "Freedom of Faith" } }
    };
    private static readonly HashSet<string> KnownTabletTitles = new HashSet<string>(
        TabletTitles.Values.SelectMany(names => names), StringComparer.OrdinalIgnoreCase);

    internal static bool IsTabletTitle(string name) { return KnownTabletTitles.Contains(name); }

    private static void Add(Dictionary<string, FilterEntry> entries, string category, string name, bool stackable)
    {
        if (entries.ContainsKey(name) || !SafeName.IsMatch(name) || name != name.Trim())
            return;
        bool gear = category == "Gear";
        var gem = Uncut.Match(name);
        string type = gem.Success ? gem.Groups[1].Value : name;
        string conditions = "BaseType == \"" + type + "\"";
        if (gem.Success)
            conditions += "\nGemLevel " + gem.Groups[2].Value;
        if (gear || category == "Trial Keys" || category == "Tablets")
            conditions += "\nRarity <= Rare";
        string[] titles = null;
        if (category == "Tablets") TabletTitles.TryGetValue(name, out titles);
        entries.Add(name, new FilterEntry {
            Name = name, Key = gear ? "Gear:" + name : name, Category = category,
            UniqueTitles = titles,
            Conditions = conditions, Gear = gear, Stackable = stackable && !gear && !gem.Success
        });
    }

    internal static FilterEntry[] Build(string sourceText, IEnumerable<string> marketNames)
    {
        var entries = new Dictionary<string, FilterEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in ItemCatalog.Read("FilterBases.tsv"))
            if (row.Length == 3)
                Add(entries, row[0], row[1], row[2] == "1");

        // Market names include the level, but the filter takes it as a
        // separate equality condition. Use only the known levels per family.
        foreach (var row in ItemCatalog.Read("GroundItems.tsv"))
            if (row.Length == 2 && row[0] == "uncutgems" && Uncut.IsMatch(row[1]))
                Add(entries, "Uncut Gems", row[1], false);

        if (!String.IsNullOrWhiteSpace(sourceText))
        {
            var market = new HashSet<string>(marketNames ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            using (var reader = new StringReader(sourceText))
            {
                List<string> block = null;
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    int comment = line.IndexOf('#');
                    line = (comment < 0 ? line : line.Substring(0, comment)).TrimStart('\uFEFF').Trim();
                    if (line == "Show" || line == "Hide" || line == "Minimal")
                    {
                        if (block != null) Extend(entries, market, block);
                        block = new List<string>();
                    }
                    else if (block != null && line.Length > 0)
                        block.Add(line);
                }
                if (block != null) Extend(entries, market, block);
            }
        }
        return entries.Values.OrderBy(e => e.Category, StringComparer.Ordinal)
            .ThenBy(e => e.Name, StringComparer.Ordinal).ToArray();
    }

    // The offline editor can verify an extra exact operand against the bundled
    // ground-item names. It never needs a price feed to populate the editor.
    internal static FilterEntry[] Editor(string sourceText)
    {
        var rows = ItemCatalog.Read("GroundItems.tsv").Where(row => row.Length == 2).ToArray();
        var entries = Build(sourceText, rows.Select(row => row[1])).ToDictionary(e => e.Name, StringComparer.OrdinalIgnoreCase);
        // An exact Stackable Currency operand can also be an omen, idol, rune, etc.
        var categories = entries.Values.Select(e => e.Category).Distinct().ToDictionary(
            name => name.Replace(" ", ""), name => name, StringComparer.OrdinalIgnoreCase);
        categories["idol"] = "Idols";
        foreach (var row in rows)
        {
            FilterEntry entry;
            string category;
            if (entries.TryGetValue(row[1], out entry) && (entry.Category == "Currency" || entry.Category == "Other") &&
                categories.TryGetValue(row[0], out category)) entry.Category = category;
        }
        foreach (var pair in LootGear.Types) Add(entries, "Gear", pair.Key, false);
        Add(entries, "Currency", "Gold", true);
        var result = entries.Values.OrderBy(e => e.Category, StringComparer.Ordinal)
            .ThenBy(e => e.Name, StringComparer.Ordinal).ToList();
        for (int tier = 1; tier <= 16; tier++)
        {
            string name = "Waystone (Tier " + tier + ")";
            result.Add(new FilterEntry {
                Name = name, Key = name, Category = "Waystones",
                Conditions = "Class == \"Waystones\"\nWaystoneTier = " + tier + "\nRarity <= Rare"
            });
        }
        return result.ToArray();
    }

    // Source lines are never pasted into generated rules. A new commodity
    // must match the market spelling exactly. Gear needs an equipment class
    // or a non-unique rarity constraint, and always gets our own rarity cap.
    private static void Extend(Dictionary<string, FilterEntry> entries, HashSet<string> market, List<string> block)
    {
        var types = new List<string>();
        var classes = new List<string>();
        bool rarity = false;
        foreach (var line in block)
        {
            if (line.StartsWith("Rarity", StringComparison.Ordinal))
            {
                if (!GearRarity.IsMatch(line)) return;
                rarity = true;
            }
            if (!line.StartsWith("BaseType", StringComparison.Ordinal) && !line.StartsWith("Class", StringComparison.Ordinal))
                continue;
            Match match = ExactList.Match(line);
            if (!match.Success) return;
            var list = match.Groups[1].Value == "Class" ? classes : types;
            foreach (Capture value in match.Groups[2].Captures)
                list.Add(value.Value);
        }
        bool gear = classes.Count == 0 ? rarity : classes.All(GearClasses.Contains);
        bool stackable = classes.Count > 0 && classes.All(c => c == "Stackable Currency" || c == "Augment" || c == "Omen");
        if (!gear && (rarity || classes.Any(c => c != "Stackable Currency" && c != "Augment" && c != "Omen" &&
            c != "Incubators" && c != "Support Gems" && c != "Skill Gems" && c != "Map Fragments" && c != "Wombgifts")))
            return;
        foreach (string name in types)
        {
            if (entries.ContainsKey(name) || name.StartsWith("Uncut ", StringComparison.Ordinal) ||
                name.Contains(" (Level ") || name.Contains(" (Tier ") ||
                name.EndsWith(" Tablet", StringComparison.OrdinalIgnoreCase) || IsTabletTitle(name) ||
                name.EndsWith("Reliquary Key", StringComparison.Ordinal) || name == "Gold")
                continue;
            if (gear)
                Add(entries, "Gear", name, false);
            else if (market.Contains(name))
                Add(entries, stackable ? "Currency" : "Other", name, stackable);
        }
    }
}
