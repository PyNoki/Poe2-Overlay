using System;
using System.Linq;
using System.Text.RegularExpressions;

// Evaluate the emitted gear blocks independently of the editor's rule model.
// Stop at the boundary so a permissive base cannot mask a missing override.
internal static class LootGearMatchTest
{
    internal static string First(string generated, string baseName, string rarity, int level, int tier)
    {
        string action = null;
        bool matches = false;
        foreach (string raw in generated.Split('\n'))
        {
            string line = raw.Trim();
            if (line == "Show" || line == "Hide" || line == LootRules.Boundary)
            {
                if (matches) return action;
                if (line == LootRules.Boundary) return "Base";
                action = line;
                matches = true;
                continue;
            }
            if (!matches || line.Length == 0 || line[0] == '#') continue;
            if (Regex.IsMatch(line, "^BaseType == \"[^\"]+\"$"))
                matches = line == "BaseType == \"" + baseName + "\"";
            else if (line == "Class == \"Waystones\"") matches = false;
            else if (line == "Rarity <= Rare")
                matches = rarity == "Normal" || rarity == "Magic" || rarity == "Rare";
            else if (Regex.IsMatch(line, @"^Rarity( Normal| Magic| Rare)+$"))
                matches = line.Split(' ').Skip(1).Contains(rarity);
            else if (Regex.IsMatch(line, @"^ItemLevel (<|>=) \d+$"))
            {
                int cutoff = Int32.Parse(line.Split(' ')[2]);
                matches = line.Contains("<") ? level < cutoff : level >= cutoff;
            }
            else if (Regex.IsMatch(line, @"^UnidentifiedItemTier (<=|>=) \d+$"))
            {
                int cutoff = Int32.Parse(line.Split(' ')[2]);
                matches = line.Contains("<=") ? tier <= cutoff : tier >= cutoff;
            }
            else if (!Regex.IsMatch(line, @"^(DisableDropSound|SetFontSize|Set(Text|Background|Border)Color|PlayEffect|MinimapIcon|PlayAlertSound|CustomAlertSoundOptional)\b"))
                throw new InvalidOperationException("Unexpected gear filter condition " + line);
        }
        throw new InvalidOperationException("Missing loot filter boundary.");
    }

    internal static void CheckLevels(FilterEntry[] entries)
    {
        const string name = "Storm Dagger";
        var rules = new LootProfile().Rules;
        var dagger = new LootRule { MinLevel = 82 };
        rules["Gear:" + name] = dagger;
        foreach (int cutoff in new[] { 0, 3 })
        {
            dagger.HideBelowTier = cutoff;
            string text = LootRules.Generate(entries, rules, "Show\n");
            foreach (string rarity in new[] { "Normal", "Magic", "Rare", "Unique" })
            foreach (int level in new[] { 80, 81, 82, 83 })
            foreach (int tier in new[] { 2, 3, 5 })
            {
                string expected = rarity == "Unique" ? "Base" : level < 82 || tier < cutoff ? "Hide" : "Show";
                string actual = First(text, name, rarity, level, tier);
                if (actual != expected)
                    throw new InvalidOperationException(String.Format(
                        "Storm Dagger {0} iLvl {1} T{2} cutoff T{3} expected {4}, got {5}.",
                        rarity, level, tier, cutoff, expected, actual));
            }
        }
        dagger.HideBelowTier = 0;
        dagger.SetRarityTier(2, LootRule.Excluded);
        var copy = dagger.Copy();
        dagger.SetRarityTier(2, 3);
        if (copy.TierFor(2) != LootRule.Excluded) throw new InvalidOperationException("Shared rarity history");
        foreach (int rare in new[] { LootRule.UseBase, LootRule.Excluded, 2, 3, 4, 5 })
        {
            dagger.SetRarityTier(2, rare);
            string text = LootRules.Generate(entries, rules, "Show\n");
            foreach (string rarity in new[] { "Normal", "Magic", "Rare", "Unique" })
            foreach (int level in new[] { 1, 80, 81, 82, 83, 100 })
            foreach (int tier in new[] { 0, 1, 2, 3, 4, 5 })
            {
                bool isRare = rarity == "Rare";
                string expected = rarity == "Unique" || isRare && rare == LootRule.UseBase ? "Base" :
                    level < 82 || isRare && (rare == LootRule.Excluded || tier < rare) ? "Hide" : "Show";
                if (First(text, name, rarity, level, tier) != expected)
                    throw new InvalidOperationException("Wrong match for " + rarity + " ilvl " + level +
                        " T" + tier + " and Rare setting " + rare);
            }
            if (First(text, "Other Dagger", "Rare", 80, 1) != "Base")
                throw new InvalidOperationException("An unrelated base matched the Storm Dagger rule.");
        }
        // A high tier wins even when both the rarity and the level would hide it.
        dagger.SetRarityTier(2, LootRule.Excluded);
        foreach (int threshold in new[] { 2, 3, 4, 5 })
        {
            dagger.AlwaysShowTier = threshold;
            var text = LootRules.Generate(entries, rules, "Show\n");
            foreach (string rarity in new[] { "Normal", "Magic", "Rare", "Unique" })
            foreach (int level in new[] { 1, 80, 81, 82, 83 })
            foreach (int tier in new[] { 0, 1, 2, 3, 4, 5 })
            {
                bool show = tier >= threshold || (rarity == "Normal" || rarity == "Magic") && level >= 82;
                string expected = rarity == "Unique" ? "Base" : show ? "Show" : "Hide";
                if (First(text, name, rarity, level, tier) != expected)
                    throw new InvalidOperationException("Tier exception failed for " + rarity + " ilvl " + level +
                        " T" + tier + " OR T" + threshold);
            }
        }
        dagger.AlwaysShowTier = 0;
        dagger.RarityTiers = null;
        dagger.Rarity = "Magic";
        string legacy = LootRules.Generate(entries, rules, "Show\n");
        if (First(legacy, name, "Normal", 80, 2) != "Base" || First(legacy, name, "Rare", 84, 2) != "Base" ||
            First(legacy, name, "Magic", 80, 2) != "Hide" || First(legacy, name, "Magic", 82, 2) != "Show")
            throw new InvalidOperationException("Existing Magic rule must leave other rarities to the base.");
        dagger.SetRarityTier(2, 3);
        dagger.Hidden = true;
        string hidden = LootRules.Generate(entries, rules, "Show\n");
        if (First(hidden, name, "Normal", 83, 2) != "Base" || First(hidden, name, "Magic", 82, 2) != "Hide" ||
            First(hidden, name, "Rare", 82, 2) != "Hide" || First(hidden, name, "Rare", 82, 3) != "Base" ||
            First(hidden, name, "Rare", 81, 2) != "Base" || First(hidden, name, "Unique", 82, 2) != "Base")
            throw new InvalidOperationException("Hide must respect checked rarities, tiers and item level.");
        dagger.AlwaysShowTier = 3;
        string priority = LootRules.Generate(entries, rules, "Hide\n");
        if (First(priority, name, "Magic", 82, 3) != "Show" || First(priority, name, "Normal", 80, 3) != "Show" ||
            First(priority, name, "Magic", 82, 2) != "Hide" || First(priority, name, "Unique", 83, 5) != "Base")
            throw new InvalidOperationException("Always show must precede Hide without including uniques.");
        RarityLevels(entries);
        Console.WriteLine("PASS  Gear levels and tiers by rarity, OR exceptions, unique exclusion and existing rules.");
    }

    private static void RarityLevels(FilterEntry[] entries)
    {
        const string name = "Storm Dagger";
        var rules = new LootProfile().Rules;
        var rule = new LootRule { MinLevel = 82 };
        rules["Gear:" + name] = rule;
        rule.SetRarityLevel(0, 1);
        rule.SetRarityLevel(2, 85);
        rule.MinLevel = 83;
        foreach (int cutoff in new[] { 0, 2 })
        {
            rule.HideBelowTier = cutoff;
            string generated = LootRules.Generate(entries, rules, "Show\n");
            foreach (string rarity in new[] { "Normal", "Magic", "Rare", "Unique" })
            foreach (int level in new[] { 1, 82, 83, 84, 85 })
            foreach (int tier in new[] { 1, 2, 5 })
            {
                int minimum = rarity == "Normal" ? 1 : rarity == "Magic" ? 83 : 85;
                string expected = rarity == "Unique" ? "Base" : level < minimum || tier < cutoff ? "Hide" : "Show";
                if (First(generated, name, rarity, level, tier) != expected)
                    throw new InvalidOperationException("Wrong minimum for " + rarity + " iLvl " + level + " T" + tier);
            }
        }

        rule.Rarity = "Rare";
        string legacy = LootRules.Generate(entries, rules, "Show\n");
        if (First(legacy, name, "Normal", 1, 3) != "Base" || First(legacy, name, "Magic", 84, 3) != "Base" ||
            First(legacy, name, "Rare", 84, 3) != "Hide" || First(legacy, name, "Rare", 85, 2) != "Show")
            throw new InvalidOperationException("A per-rarity minimum changed an existing single-rarity rule's scope.");

        rule.SetRarityTier(0, LootRule.AllTiers);
        rule.SetRarityLevel(1, 80);
        rule.AlwaysShowTier = 3;
        foreach (int magic in new[] { LootRule.UseBase, LootRule.Excluded })
        foreach (bool hide in new[] { false, true })
        {
            rule.SetRarityTier(1, magic);
            rule.Hidden = hide;
            string text = LootRules.Generate(entries, rules, "Show\n");
            if (First(text, name, "Magic", 1, 2) != (hide || magic == LootRule.UseBase ? "Base" : "Hide") ||
                First(text, name, "Magic", 1, 3) != "Show" || First(text, name, "Rare", 1, 3) != "Show" ||
                First(text, name, "Rare", 84, 1) != (hide ? "Base" : "Hide") ||
                First(text, name, "Rare", 85, 1) != "Hide" || First(text, name, "Rare", 85, 2) != (hide ? "Base" : "Show") ||
                First(text, name, "Normal", 1, 1) != (hide ? "Hide" : "Show") || First(text, name, "Unique", 99, 5) != "Base")
                throw new InvalidOperationException("An item level changed a tier exception, exclusion or Hide range.");
        }
    }
}
