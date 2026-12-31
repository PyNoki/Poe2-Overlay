using System;
using System.Linq;

internal static class LootLabelMatchTest
{
    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("Loot label match: " + reason);
    }

    internal static void Run()
    {
        var entries = FilterCatalog.Editor(null);
        var resolve = LootLabelMatch.Resolver(entries);
        Action<string, string> match = (text, key) =>
            Check(resolve(text) == entries.Single(e => e.Key == key), text + " should open " + key);

        // Include the ground reader's reference pile, preserving each actual
        // base and gem level even when several similar entries are visible.
        match("4x REGAL SHARD", "Regal Shard");
        match("Orb of Augmentation", "Orb of Augmentation");
        match(" 4 × Scroll  of Wisdom ", "Scroll of Wisdom");
        match("Uncut Support Gem (Level 5)", "Uncut Support Gem (Level 5)");
        match("Uncut Skill Gem ( LEVEL18 )", "Uncut Skill Gem (Level 18)");
        match("uncut spirit gem level 10", "Uncut Spirit Gem (Level 10)");
        match("1540 GOLD", "Gold");
        match("1,540 Gold", "Gold");
        match("1 234 567 Gold", "Gold");
        match("Freebooter Cap (Tier 4)", "Gear:Freebooter Cap");
        match("REFINED TRAP (TIER 2) •", "Gear:Refined Trap");
        match("Refined Trap ( Tier 2 ) ▪ ▪", "Gear:Refined Trap");
        match("Gelid Staff ■", "Gear:Gelid Staff");
        match("SUPERIOR ARCANE RAIMENT", "Gear:Arcane Raiment");
        match("Superior  Arcane Raiment (Tier 3) ▪", "Gear:Arcane Raiment");
        match("Exceptional Knight Armour", "Gear:Knight Armour");
        match("EXCEPTIONAL KNIGHT ARMOUR (TIER 4) ▪ ▪ ▪", "Gear:Knight Armour");
        match("Diluted Liquid Guilt", "Diluted Liquid Guilt");
        match("Two–Stone Ring ( tier 1 )", "Gear:Two-Stone Ring");
        match("Heavy Belt", "Gear:Heavy Belt");
        match("Heavy Belt Tier 5", "Gear:Heavy Belt");
        match("Waystone ( Tier 5 )", "Waystone (Tier 5)");
        match("WAYSTONE (TIER 15)", "Waystone (Tier 15)");
        match("12XGlassblower’s Bauble", "Glassblower's Bauble");
        match("Greater Exalted Orb", "Greater Exalted Orb");
        match("Morrigans Insight", "Mórrigan's Insight");
        match("INSCRIBED  ULTIMATUM", "Inscribed Ultimatum");
        match("IRRADIATED  TABLET", "Irradiated Tablet");

        foreach (string bad in new[] { null, "", "Go to camp", "Unknown", "Divine Orb stash", "Divine Orb\nChaos Orb",
            "0x Regal Shard", "x Regal Shard", "2x Heavy Belt", "1,54 Gold", "0 Gold", "Divine Orb (Tier 3)",
            "Uncut Skill Gem", "Uncut Skill Gem (Level I8)", "Uncut Skill Gem (Level 1 8)",
            "Uncut Support Gem (Level 18)", "2x Uncut Skill Gem (Level 18)", "Freebooter Cap (Tier 6)",
            "Fine Heavy Belt of Thorns", "Headhunter", "Heavy Belt (Level 4)", "Waystone", "Waystone (Tier 17)",
            "Waystone (Tier 1 5)", "Waystone (Tier I5)", "Waystone (Level 15)", "Hourglass Hideout",
            "Checkpoint", "Chimeral Inscribed Ultimatum", "Balbala's Barya", "2x Inscribed Ultimatum",
            "Inscribed Ultimatum (Tier 3)", "Superior Djinn Barya", "Test of Time Barya (Level 4)",
            "2x Irradiated Tablet", "Superior Breach Tablet", "Exceptional Ritual Tablet", "Unknown Tablet",
            "Refined Trap (Tier 2) • Chaos Orb", "Refined Trap (Tier 9) •", "Refined • Trap",
            "Superior Divine Orb", "Superior Waystone (Tier 3)", "2x Superior Arcane Raiment",
            "Superior Arcane Raiment (Tier 6)", "Superior Arcane Raiment (Level 3)", "Superior Heavy Belt of Thorns",
            "Exceptional Chaos Orb", "Exceptional Waystone (Tier 3)", "2x Exceptional Knight Armour",
            "Exceptional Knight Armour (Tier 6)", "Exceptional Superior Knight Armour", "ExceptionalKnight Armour" })
            Check(resolve(bad) == null, "unexpected match for " + bad);

        // Every exact entry must round-trip, including source-specific entries.
        foreach (var entry in entries) Check(resolve(entry.Name) == entry, "catalog mismatch for " + entry.Name);
        var scan = LootLabelMatch.Resolver(entries, true);
        Check(scan("The Grand Project").Key == "Unique:Irradiated Tablet" &&
            scan("VISIONS OF PARADISE Irradiated Tablet").Key == "Unique:Irradiated Tablet" &&
            scan("Season of the Hunt").Key == "Unique:Overseer Tablet" &&
            scan("Clear Skies Breach Tablet") == null && scan("2x Freedom of Faith") == null &&
            scan("Grand Project") == null && scan("Irradiated Tablet (Tier 3)") == null,
            "only a complete, unambiguous tablet title selects its unique rule");
        foreach (var tablet in entries.Where(e => e.Category == "Tablets"))
        {
            var hit = scan(tablet.Name.ToUpperInvariant());
            Check(hit == tablet && !hit.UniqueOnly && hit.Variant == LootVariant.Unknown,
                "base label does not imply unique rarity or quality for " + tablet.Name);
        }
        foreach (string name in new[] { "Inscribed Ultimatum", "Djinn Barya", "Test of Cunning Barya",
            "Test of Strength Barya", "Test of Time Barya", "Test of Will Barya" })
        {
            var trial = scan(name.ToUpperInvariant());
            Check(trial != null && trial.Key == name && trial.Category == "Trial Keys" && !trial.Gear &&
                !trial.Stackable && trial.Variant == LootVariant.Unknown, "non-stackable trial key " + name);
        }
        var armour = resolve("Knight Armour");
        var plain = scan("Knight Armour");
        var superior = scan("Superior Knight Armour");
        var exceptional = scan("EXCEPTIONAL Knight Armour (Tier 2) ▪ ▪ ▪");
        Check(plain.Variant == LootVariant.Plain && superior.Variant == LootVariant.Superior &&
            exceptional.Variant == LootVariant.Exceptional && armour.Variant == LootVariant.Unknown &&
            new[] { plain, superior, exceptional }.All(e => e.Key == armour.Key && e.Name == armour.Name &&
                e.Conditions == armour.Conditions), "scan variants preserve one base and never change the catalog");
        Check(scan("Exceptional Verisium") == resolve("Exceptional Verisium") &&
            scan("Exceptional Verisium").Variant == LootVariant.Unknown, "exact currency name wins over prefix");
        var extra = new FilterEntry { Key = "Gear:Tester's Helm", Name = "Tester's Helm", Gear = true };
        var conflict = new FilterEntry { Key = "Gear:Testers Helm", Name = "Testers Helm", Gear = true };
        var named = new FilterEntry { Key = "Gear:Superior Testers Helm", Name = "Superior Testers Helm", Gear = true };
        Check(LootLabelMatch.Resolve("Superior Testers Helm", new[] { extra, conflict }) == null &&
            LootLabelMatch.Resolve("Exceptional Testers Helm", new[] { extra, conflict }) == null &&
            LootLabelMatch.Resolve("Superior Testers Helm (Tier 3)", new[] { extra, named }) == named,
            "quality prefixes must respect ambiguous and exact catalog names");
        Check(LootLabelMatch.Resolve("Testers Helm", new[] { extra }) == extra &&
            LootLabelMatch.Resolve("Testers Helm", new[] { extra, conflict }) == null &&
            resolve("Testers Helm") == null, "ambiguous or stale source catalog");
        Console.WriteLine("PASS  Ground label selection for stacks, gold, gear, tablets, trial keys, gem levels and waystone tiers.");
    }
}
