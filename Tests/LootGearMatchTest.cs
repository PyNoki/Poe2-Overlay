using System;
using System.Linq;
using System.Text.RegularExpressions;

// Evaluate the emitted gear blocks independently of the editor's rule model.
// Stop at the boundary so a permissive base cannot mask a missing override.
internal static class LootGearMatchTest
{
    internal static string First(string generated, string baseName, string rarity, int level, int? tier,
        int quality = 0, int sockets = 0, bool? identified = null)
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
            else if (Regex.IsMatch(line, @"^Rarity( Normal| Magic| Rare| Unique)+$"))
                matches = line.Split(' ').Skip(1).Contains(rarity);
            else if (line == "Identified True" || line == "Identified False")
                matches = (line == "Identified True") == (identified ?? !tier.HasValue);
            else if (Regex.IsMatch(line, @"^ItemLevel (<|>=) \d+$"))
            {
                int cutoff = Int32.Parse(line.Split(' ')[2]);
                matches = line.Contains("<") ? level < cutoff : level >= cutoff;
            }
            else if (Regex.IsMatch(line, @"^UnidentifiedItemTier (<=|>=) \d+$"))
            {
                int cutoff = Int32.Parse(line.Split(' ')[2]);
                // An absent tier satisfies neither comparison, unlike a numeric zero.
                matches = tier.HasValue && (line.Contains("<=") ? tier.Value <= cutoff : tier.Value >= cutoff);
            }
            else if (Regex.IsMatch(line, @"^(Quality|Sockets) (?:(?:[<>]=?|==?) )?\d+$"))
            {
                var parts = line.Split(' ');
                int actual = parts[0] == "Quality" ? quality : sockets;
                int cutoff = Int32.Parse(parts.Last());
                switch (parts[1])
                {
                    case "<": matches = actual < cutoff; break;
                    case ">": matches = actual > cutoff; break;
                    case "<=": matches = actual <= cutoff; break;
                    case ">=": matches = actual >= cutoff; break;
                    default: matches = actual == cutoff; break;
                }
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
            First(hidden, name, "Magic", 81, 2) != "Base" || First(hidden, name, "Rare", 81, 2) != "Hide" ||
            First(hidden, name, "Rare", 81, 3) != "Hide" || First(hidden, name, "Unique", 82, 2) != "Base")
            throw new InvalidOperationException("Hide must respect checked rarities, tiers and item level.");
        dagger.AlwaysShowTier = 3;
        string priority = LootRules.Generate(entries, rules, "Hide\n");
        if (First(priority, name, "Magic", 82, 3) != "Show" || First(priority, name, "Normal", 80, 3) != "Show" ||
            First(priority, name, "Magic", 82, 2) != "Hide" || First(priority, name, "Unique", 83, 5) != "Base")
            throw new InvalidOperationException("Always show must precede Hide without including uniques.");
        UntieredGear(entries);
        TieredHide(entries);
        TierExceptionLevels(entries);
        RarityLevels(entries);
        Variants(entries);
        UniqueFocus(entries);
        UniqueBelts(entries);
        Console.WriteLine("PASS  Gear variants, levels and tiers by rarity, OR exceptions, unique exclusion and existing rules.");
    }

    private static void TierExceptionLevels(FilterEntry[] entries)
    {
        foreach (string name in new[] { "Storm Dagger", "Knight Armour" })
        {
            int extra = name == "Storm Dagger" ? 2 : 3;
            var rules = new LootProfile().Rules;
            var rule = new LootRule { Variants = LootVariant.Exceptional, MinLevel = 82,
                AlwaysShowTier = 5, TierRequiresLevel = true };
            rules["Gear:" + name] = rule;
            string text = LootRules.Generate(entries, rules, "Show\n");
            foreach (string rarity in new[] { "Normal", "Magic", "Rare", "Unique" })
            foreach (int level in new[] { 81, 82, 83 })
            foreach (int? tier in new int?[] { null, 4, 5 })
            foreach (int quality in new[] { 0, 20, 21 })
            foreach (int sockets in new[] { extra - 1, extra })
            {
                bool visible = level >= 82 && (tier == 5 || quality > 20 || sockets >= extra);
                string expected = rarity == "Unique" ? "Base" : visible ? "Show" : "Hide";
                string actual = First(text, name, rarity, level, tier, quality, sockets);
                if (actual != expected)
                    throw new InvalidOperationException(String.Format(
                        "{0} {1} ilvl {2} tier {3} Q{4} sockets {5} expected {6}, got {7}.",
                        name, rarity, level, tier, quality, sockets, expected, actual));
            }

            rule.SetRarityLevel(1, 80);
            rule.SetRarityLevel(2, 85);
            rule.SetRarityTier(2, LootRule.Excluded);
            text = LootRules.Generate(entries, rules, "Show\n");
            if (First(text, name, "Normal", 81, 5) != "Hide" || First(text, name, "Normal", 82, 5) != "Show" ||
                First(text, name, "Magic", 79, 5) != "Hide" || First(text, name, "Magic", 80, 5) != "Show" ||
                First(text, name, "Rare", 84, 5) != "Hide" || First(text, name, "Rare", 85, 5) != "Show" ||
                First(text, name, "Rare", 85, 4, 21) != "Hide" || First(text, name, "Unique", 85, 5) != "Base")
                throw new InvalidOperationException("Tier exceptions must honor each rarity's minimum even for an unchecked rarity.");

            rule.TierRequiresLevel = false;
            text = LootRules.Generate(entries, rules, "Hide\n");
            if (First(text, name, "Rare", 1, 5) != "Show" || First(text, name, "Magic", 79, 4, 21) != "Hide")
                throw new InvalidOperationException("Removing the minimum from OR show must only relax the tier exception.");
        }
    }

    private static void UntieredGear(FilterEntry[] entries)
    {
        const string name = "Linen Belt";
        var rules = new LootProfile().Rules;
        foreach (var rule in new[] { new LootRule { RarityTiers = new[] { 4, 4, 4 } }, new LootRule { HideBelowTier = 4 } })
        {
            rules["Gear:" + name] = rule;
            string text = LootRules.Generate(entries, rules, "Show\n");
            foreach (string rarity in new[] { "Normal", "Magic", "Rare", "Unique" })
            foreach (int? tier in new int?[] { null, 0, 1, 2, 3, 4, 5 })
            {
                string expected = rarity == "Unique" ? "Base" : tier.GetValueOrDefault() >= 4 ? "Show" : "Hide";
                string actual = First(text, name, rarity, 82, tier);
                if (actual != expected || First(text, "Heavy Belt", rarity, 82, tier) != "Base")
                    throw new InvalidOperationException(String.Format(
                        "Linen Belt T4+ {0} tier {1} expected {2}, got {3}. Heavy Belt must use base.",
                        rarity, tier.HasValue ? tier.ToString() : "absent", expected, actual));
            }
        }

        rules["Gear:" + name] = new LootRule { RarityTiers = new[] { LootRule.UseBase, LootRule.AllTiers, 4 },
            AlwaysShowTier = 3, MinLevel = 82 };
        string mixed = LootRules.Generate(entries, rules, "Show\n");
        if (First(mixed, name, "Normal", 82, null) != "Base" ||
            First(mixed, name, "Magic", 82, null) != "Show" ||
            First(mixed, name, "Rare", 82, null) != "Hide" ||
            First(mixed, name, "Rare", 80, 3) != "Show" ||
            First(mixed, name, "Normal", 80, 3) != "Show" ||
            First(mixed, name, "Unique", 82, 4) != "Base")
            throw new InvalidOperationException("A tier fallback changed inheritance, all tiers or the OR exception.");
    }

    private static void TieredHide(FilterEntry[] entries)
    {
        const string name = "Assassin Garb";
        var rules = new LootProfile().Rules;
        var rule = new LootRule { Hidden = true, MinLevel = 82, HideBelowTier = 4,
            Variants = LootVariant.Plain | LootVariant.Superior };
        rules["Gear:" + name] = rule;
        string text = LootRules.Generate(entries, rules, "Show\n");
        foreach (string rarity in new[] { "Normal", "Magic", "Rare", "Unique" })
        foreach (int level in new[] { 81, 82 })
        foreach (int? tier in new int?[] { null, 0, 3, 4, 5 })
        foreach (int quality in new[] { 0, 20, 21 })
        foreach (int sockets in new[] { 2, 3 })
        {
            if (rarity == "Normal" && tier.HasValue) continue;
            bool targeted = rarity != "Unique" && quality <= 20 && sockets < 3;
            string expected = targeted && (level < 82 || tier.GetValueOrDefault() < 4) ? "Hide" : "Base";
            string actual = First(text, name, rarity, level, tier, quality, sockets);
            if (actual != expected)
                throw new InvalidOperationException(String.Format(
                    "Assassin Garb {0} ilvl {1} tier {2} Q{3} sockets {4} expected {5}, got {6}.",
                    rarity, level, tier.HasValue ? tier.ToString() : "absent", quality, sockets, expected, actual));
        }

        if (First(text, name, "Normal", 82, null, identified: false) != "Hide" ||
            First(text, name, "Normal", 82, null, 0, 3, identified: false) != "Base")
            throw new InvalidOperationException("A Normal garb without a tier must only match the selected variants.");

        rule.AlwaysShowTier = 3;
        text = LootRules.Generate(entries, rules, "Hide\n");
        if (First(text, name, "Rare", 81, 3) != "Show" || First(text, name, "Magic", 81, 4, 21) != "Show" ||
            First(text, name, "Rare", 82, null) != "Hide" || First(text, name, "Unique", 81, 3) != "Base")
            throw new InvalidOperationException("OR show must precede both minimums and preserve unique protection.");

        rule.AlwaysShowTier = 0;
        rule.ProtectUniques = false;
        text = LootRules.Generate(entries, rules, "Show\n");
        if (First(text, name, "Unique", 81, 3) != "Base" || First(text, name, "Unique", 82, 3) != "Hide" ||
            First(text, name, "Unique", 82, 4) != "Base" || First(text, name, "Unique", 82, 3, 21) != "Base")
            throw new InvalidOperationException("A tiered Hide must retain the explicit unique level and variant range.");
    }

    private static void UniqueFocus(FilterEntry[] entries)
    {
        const string name = "Sacred Focus";
        const string source = "Show\n    BaseType == \"Sacred Focus\"\n    Rarity Unique\n    PlayAlertSound 6 300\n";
        var rules = new LootProfile().Rules;
        var focus = new LootRule { Hidden = true };
        rules["Gear:" + name] = focus;
        string text = LootRules.Generate(entries, rules, source);
        if (First(text, name, "Rare", 82, 0) != "Hide" || First(text, name, "Unique", 82, 0) != "Base" ||
            !text.EndsWith(source, StringComparison.Ordinal))
            throw new InvalidOperationException("Hiding Sacred Focus must keep the original unique rule and alert.");
        focus.ProtectUniques = false;
        focus.MinLevel = 80;
        focus.Variants = LootVariant.Plain | LootVariant.Superior;
        text = LootRules.Generate(entries, rules, source);
        if (First(text, name, "Unique", 82, 0) != "Hide" ||
            First(text, name, "Unique", 80, 0, 15) != "Hide" ||
            First(text, name, "Unique", 79, 0) != "Base" ||
            First(text, name, "Unique", 80, 0, 0, 2) != "Base" ||
            First(text, "Other Focus", "Unique", 90, 0) != "Base")
            throw new InvalidOperationException("Unprotected uniques must still match the selected base, level and variants.");
        focus.Hidden = false;
        text = LootRules.Generate(entries, rules, source);
        if (First(text, name, "Unique", 79, 0) != "Base" ||
            First(text, name, "Unique", 80, 0, 22) != "Base" || First(text, name, "Unique", 80, 0) != "Base")
            throw new InvalidOperationException("A Show exclusion must never hide uniques.");
    }

    private static void UniqueBelts(FilterEntry[] entries)
    {
        var heavy = entries.Single(e => e.Key == "Gear:Heavy Belt");
        var utility = entries.Single(e => e.Key == "Gear:Utility Belt");
        var item = heavy.WithVariant(LootVariant.Superior).UniqueVersion();
        if (!item.UniqueOnly || item.Gear || item.Stackable || item.Key != "Unique:Heavy Belt" ||
            item.BaseName != heavy.Name || item.DropName != "Unique Heavy Belt" ||
            item.Conditions != "BaseType == \"Heavy Belt\"\nRarity Unique" || heavy.UniqueOnly)
            throw new InvalidOperationException("Unique gear must keep the exact base without any variant restrictions.");

        var book = new LootBook();
        var rules = book.Profiles[0].Rules;
        var preset = LootPreset.Capture("Unique belts", new LootStyle { Sound = 6, Volume = 210 }, true);
        book.Presets.Add(preset);
        LootPreset.Validate(book.Presets);
        foreach (var belt in new[] { heavy, utility })
        {
            rules[belt.UniqueKey] = new LootRule();
            preset.ApplyTo(rules[belt.UniqueKey]);
        }
        // Exercise both protection settings and an independent unique-only rule.
        rules[heavy.Key] = new LootRule { Hidden = true, ProtectUniques = false };
        string text = LootRules.Generate(entries, rules, "Hide\n").Replace("\r", "");
        if (Regex.Matches(text, "Rarity Unique\n").Count != 2 ||
            Regex.Matches(text, "PlayAlertSound 6 210").Count != 2 ||
            text.IndexOf("Rarity Unique", StringComparison.Ordinal) > text.IndexOf("Rarity <= Rare", StringComparison.Ordinal) ||
            First(text, heavy.Name, "Unique", 1, null) != "Show" ||
            First(text, utility.Name, "Unique", 85, 5, 22, 3) != "Show" ||
            First(text, "Linen Belt", "Unique", 85, null) != "Base")
            throw new InvalidOperationException("Unique belt overrides must precede and replace legacy unique handling.");
        foreach (string rarity in LootRule.GearRarities)
            if (First(text, heavy.Name, rarity, 83, 5) != "Hide" || First(text, utility.Name, rarity, 83, 5) != "Base")
                throw new InvalidOperationException("A unique rule affected ordinary " + rarity + " belts.");

        rules[utility.Key] = new LootRule { Hidden = true };
        var changed = book.WithPreset(preset, LootPreset.Capture(preset.Name, new LootStyle { Sound = 9, Volume = 170 }, true));
        text = LootRules.Generate(entries, changed.Profiles[0].Rules, "Hide\n");
        if (Regex.Matches(text, "PlayAlertSound 9 170").Count != 2 || text.Contains("PlayAlertSound 6 210") ||
            First(text, utility.Name, "Rare", 82, null) != "Hide" || First(text, utility.Name, "Unique", 82, null) != "Show")
            throw new InvalidOperationException("Both unique belts must follow their linked preset independently of ordinary Hide.");

        rules.Remove(heavy.UniqueKey);
        rules[utility.Key].Hidden = false;
        rules[utility.UniqueKey].Hidden = true;
        text = LootRules.Generate(entries, rules, "Show\n");
        if (First(text, heavy.Name, "Unique", 80, null) != "Hide" ||
            First(text, utility.Name, "Unique", 80, null) != "Hide" || First(text, utility.Name, "Magic", 80, null) != "Show")
            throw new InvalidOperationException("Removing a unique override must restore the previous protection choice.");

        foreach (string key in new[] { "Unique:Divine Orb", "Unique:Unknown", "Unique:Heavy Belt\"\nShow" })
            RejectUnique(entries, key, new LootRule());
        foreach (var invalid in new[] { new LootRule { Rarity = "Normal" }, new LootRule { MinStack = 2 },
            new LootRule { MinLevel = 82 }, new LootRule { AlwaysShowTier = 5 }, new LootRule { Variants = LootVariant.Plain } })
            RejectUnique(entries, heavy.UniqueKey, invalid);
    }

    private static void RejectUnique(FilterEntry[] entries, string key, LootRule rule)
    {
        var rules = new LootProfile().Rules;
        rules[key] = rule;
        try { LootRules.Generate(entries, rules, "Show\n"); }
        catch (System.IO.IOException) { return; }
        throw new InvalidOperationException("Invalid unique key or condition accepted for " + key);
    }

    private static void Variants(FilterEntry[] entries)
    {
        var rules = new LootProfile().Rules;
        var rule = new LootRule();
        foreach (string name in new[] { "Knight Armour", "Adorned Gloves" })
        {
            rules.Clear();
            rules["Gear:" + name] = rule;
            int extra = name == "Knight Armour" ? 3 : 2;
            for (int mask = 1; mask <= 7; mask++)
            foreach (bool hide in new[] { false, true })
            {
                rule.Variants = (LootVariant)mask;
                rule.Hidden = hide;
                string text = LootRules.Generate(entries, rules, "Show\n");
                if (mask == 7 && (text.Contains("Quality ") || text.Contains("Sockets ")))
                    throw new InvalidOperationException("All variants should preserve the original unqualified blocks.");
                foreach (int quality in new[] { 0, 1, 20, 21, 30 })
                foreach (int sockets in new[] { 0, extra - 1, extra })
                {
                    var variant = quality > 20 || sockets >= extra ? LootVariant.Exceptional :
                        quality > 0 ? LootVariant.Superior : LootVariant.Plain;
                    bool included = (rule.Variants & variant) != 0;
                    string expected = hide ? (included ? "Hide" : "Base") : (included ? "Show" : "Hide");
                    if (First(text, name, "Normal", 82, 0, quality, sockets) != expected ||
                        First(text, name, "Unique", 82, 0, quality, sockets) != "Base")
                        throw new InvalidOperationException(String.Format(
                            "{0} Q{1} sockets {2} mask {3} hide {4} expected {5}, unique must use base.",
                            name, quality, sockets, mask, hide, expected));
                }
            }
        }

        const string armour = "Knight Armour";
        rules.Clear();
        rules["Gear:" + armour] = new LootRule { Variants = LootVariant.Superior, MinLevel = 82,
            RarityTiers = new[] { LootRule.UseBase, 2, LootRule.Excluded }, AlwaysShowTier = 3 };
        foreach (bool hide in new[] { false, true })
        {
            rules["Gear:" + armour].Hidden = hide;
            string text = LootRules.Generate(entries, rules, "Show\n");
            if (First(text, armour, "Normal", 82, 1, 1) != "Base" ||
                First(text, armour, "Normal", 82, 1, 0) != "Base" ||
                First(text, armour, "Normal", 81, null, 1) != "Base" ||
                First(text, armour, "Magic", 81, 1, 1) != "Hide" ||
                First(text, armour, "Magic", 82, 1, 1) != "Hide" ||
                First(text, armour, "Magic", 82, null, 1) != "Hide" ||
                First(text, armour, "Magic", 82, 2, 1) != (hide ? "Base" : "Show") ||
                First(text, armour, "Magic", 82, 2, 1, 3) != (hide ? "Base" : "Hide") ||
                First(text, armour, "Rare", 82, 1, 1) != (hide ? "Base" : "Hide") ||
                First(text, armour, "Rare", 81, null, 1) != (hide ? "Base" : "Hide") ||
                First(text, armour, "Rare", 1, 3, 0) != "Show" ||
                First(text, armour, "Magic", 1, 3, 22) != "Show" ||
                First(text, armour, "Unique", 82, 3, 1) != "Base")
                throw new InvalidOperationException("Gear variants must respect level, rarity and tier exceptions.");
        }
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
                First(text, name, "Rare", 84, 1) != "Hide" || First(text, name, "Rare", 84, 2) != "Hide" ||
                First(text, name, "Rare", 85, 1) != "Hide" || First(text, name, "Rare", 85, 2) != (hide ? "Base" : "Show") ||
                First(text, name, "Normal", 1, 1) != (hide ? "Hide" : "Show") || First(text, name, "Unique", 99, 5) != "Base")
                throw new InvalidOperationException("An item level changed a tier exception, exclusion or Hide range.");
        }
    }
}
