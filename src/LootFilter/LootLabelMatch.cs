using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

// A click selects an existing editor entry. OCR can never create a new base
// name, infer a unique from its base, or supply text to a generated rule.
internal static class LootLabelMatch
{
    private const RegexOptions IgnoreCase = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;
    private static readonly Regex Gold = new Regex(
        @"\A(?:[1-9][0-9]{0,8}|[1-9][0-9]{0,2}(?:(?:,\s*|\s+)[0-9]{3}){1,2})\s*Gold\z", IgnoreCase);
    private static readonly Regex Stack = new Regex(@"\A[1-9][0-9]{0,3}\s*[x×]\s*", IgnoreCase);
    private static readonly Regex Rank = new Regex(
        @"\A([^0-9()]+?)(?:\(\s*)?(Level|Tier)\s*([1-9][0-9]?)\s*\)?\z", IgnoreCase);
    private static readonly Regex Separators = new Regex(@"[\s'’‘\p{Pd}\p{Mn},()]");
    // Socket indicators sit outside the name. Windows often appends them as
    // Unicode bullet characters, especially after a closing tier parenthesis.
    private static readonly char[] Sockets = { ' ', '\t', '•', '·', '▪', '■', '●', '◦', '□', '○', '◼', '▫' };

    private static string Key(string name)
    {
        return Separators.Replace(name.Normalize(NormalizationForm.FormKD), "");
    }

    private static void Index(Dictionary<string, FilterEntry> index, string name, FilterEntry entry)
    {
        string key = Key(name);
        index[key] = index.ContainsKey(key) ? null : entry;
    }

    // Normalize the active catalog once per capture, including any extra
    // names supplied by the selected base filter. Reject ambiguous spellings.
    internal static Func<string, FilterEntry> Resolver(IEnumerable<FilterEntry> entries, bool annotateVariants = false)
    {
        var index = new Dictionary<string, FilterEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (entry == null || String.IsNullOrWhiteSpace(entry.Name) || entry.Category == "Unavailable") continue;
            Index(index, entry.Name, entry);
            if (entry.UniqueTitles == null) continue;
            // A bare tablet base says nothing about rarity. Only a complete
            // known title can open its shared unique rule directly.
            var unique = entry.UniqueVersion();
            foreach (string title in entry.UniqueTitles)
            {
                Index(index, title, unique);
                Index(index, title + " " + entry.Name, unique);
            }
        }
        return text => {
            LootVariant variant;
            var entry = Find(text, index, out variant);
            // A scan can contain several variants of one base. Never mutate
            // the catalog entry shared by those hits and the editor.
            return annotateVariants && entry != null && entry.Gear ? entry.WithVariant(variant) : entry;
        };
    }

    internal static FilterEntry Resolve(string text, IEnumerable<FilterEntry> entries)
    {
        return Resolver(entries)(text);
    }

    private static FilterEntry Find(string text, Dictionary<string, FilterEntry> index, out LootVariant variant)
    {
        variant = LootVariant.Plain;
        if (String.IsNullOrWhiteSpace(text) || text.Length > 180 || text.Contains("\n") || text.Contains("\r"))
            return null;
        string name = text.Trim().TrimEnd(Sockets);
        if (Gold.IsMatch(name)) name = "Gold";
        var stack = Stack.Match(name);
        if (stack.Success) name = name.Substring(stack.Length);

        // Validate numeric suffixes before collapsing spaces so that OCR
        // fragments like "1 8" cannot silently become level 18.
        var rank = Rank.Match(name);
        if (!rank.Success && Regex.IsMatch(name, @"\d")) return null;
        FilterEntry entry;
        if (index.TryGetValue(Key(name), out entry))
            return entry != null && (!stack.Success || entry.Stackable) ? entry : null;

        // Waystones and gems have distinct catalog entries per tier or level.
        // Only equipment can carry a separate drop tier on its base label.
        if (stack.Success) return null;
        if (rank.Success)
        {
            if (!rank.Groups[2].Value.Equals("Tier", StringComparison.OrdinalIgnoreCase) ||
                Int32.Parse(rank.Groups[3].Value) > 5) return null;
            name = rank.Groups[1].Value;
            if (index.TryGetValue(Key(name), out entry)) return entry != null && entry.Gear ? entry : null;
        }

        // Strip only a recognized gear prefix, after exact catalog names
        // (including non-gear names like Exceptional Verisium) had priority.
        var prefix = Regex.Match(name, @"\A(Superior|Exceptional)\s+", IgnoreCase);
        if (!prefix.Success || !index.TryGetValue(Key(name.Substring(prefix.Length)), out entry) ||
            entry == null || !entry.Gear) return null;
        variant = prefix.Groups[1].Value.Equals("Superior", StringComparison.OrdinalIgnoreCase) ?
            LootVariant.Superior : LootVariant.Exceptional;
        return entry;
    }
}
