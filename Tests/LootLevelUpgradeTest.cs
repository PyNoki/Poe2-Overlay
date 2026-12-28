using System;
using System.Web.Script.Serialization;

internal static class LootLevelUpgradeTest
{
    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Gear level upgrade: " + detail);
    }

    private static LootRule LegacyRule()
    {
        return new LootRule { MinLevel = 82, Variants = LootVariant.Exceptional,
            AlwaysShowTier = 5, TierRequiresLevel = true, Sound = 4, Beam = "Purple",
            PresetId = Guid.NewGuid().ToString("N") };
    }

    internal static void Run()
    {
        var json = new JavaScriptSerializer();
        var rule = LegacyRule();
        var expected = rule.Copy();
        expected.MinLevel = 81;
        Check(LootLevelUpgrade.UpgradeRule(rule) && json.Serialize(rule) == json.Serialize(expected),
            "only the minimum should change");
        Check(!LootLevelUpgrade.UpgradeRule(rule) && json.Serialize(rule) == json.Serialize(expected),
            "repeated upgrades must leave the rule intact");

        var entries = FilterCatalog.Editor(null);
        foreach (string name in new[] { "Storm Dagger", "Knight Armour" })
        {
            var rules = new LootProfile().Rules;
            rules.Add("Gear:" + name, rule);
            string text = LootRules.Generate(entries, rules, "Show\n");
            int extra = name == "Storm Dagger" ? 2 : 3;
            foreach (int level in new[] { 80, 81, 82 })
            {
                string action = level < 81 ? "Hide" : "Show";
                Check(LootGearMatchTest.First(text, name, "Rare", level, 5) == action &&
                    LootGearMatchTest.First(text, name, "Magic", level, 4, 21) == action &&
                    LootGearMatchTest.First(text, name, "Normal", level, null, 0, extra) == action &&
                    LootGearMatchTest.First(text, name, "Rare", level, 4, 20) == "Hide" &&
                    LootGearMatchTest.First(text, name, "Unique", level, 5, 21, extra) == "Base",
                    name + " at ilvl " + level + " failed a tier, exceptional or unique check");
            }
        }

        foreach (var customize in new Action<LootRule>[] {
            r => r.MinLevel = 83, r => r.Hidden = true, r => r.AlwaysShowTier = 4,
            r => r.TierRequiresLevel = false, r => r.QuietBelowLevel = true, r => r.Variants = LootVariant.All,
            r => r.HideBelowTier = 3, r => r.ProtectUniques = false, r => r.Rarity = "Magic",
            r => r.RarityLevels = new[] { 0, 82, 0 }, r => r.RarityTiers = new[] { 1, 0, 4 },
            r => { r.MinLevel = 1; r.TierRequiresLevel = false; }, // T2 has no ilvl gate.
            r => { r.QuietBelowLevel = true; r.TierRequiresLevel = false; }
        })
        {
            var custom = LegacyRule();
            customize(custom);
            string before = json.Serialize(custom);
            Check(!LootLevelUpgrade.UpgradeRule(custom) && json.Serialize(custom) == before,
                "changed a customized or second-tier rule");
        }

        // Two unrelated players can choose the same preset name and conditions.
        // Neither small set of linked items identifies a shared legacy profile.
        foreach (string key in new[] { "Gear:Storm Dagger", "Gear:Knight Armour" })
        {
            var book = new LootBook().WithPreset(null, LootPreset.Capture("Sample T1", new LootStyle(), true));
            var profile = book.Profiles[0];
            book.Presets[0].ApplyTo(profile.Rules[key] = LegacyRule());
            string before = json.Serialize(profile);
            Check(LootLevelUpgrade.Apply(profile) == 0 && json.Serialize(profile) == before,
                "matched an unrelated group by preset or rule shape");
            int[] counts;
            bool saved = false;
            var result = LootLevelUpgrade.Upgrade(book, delegate { saved = true; }, out counts);
            Check(!saved && counts.Length == 1 && counts[0] == 0 &&
                result.GearLevelRevision == LootLevelUpgrade.Revision && json.Serialize(result.Profiles[0]) == before,
                "unrelated drafts should remain untouched on disk");
        }
        Console.WriteLine("PASS  T1 item level migration, exceptional and T5 thresholds, protected uniques and unrelated rules.");
    }
}
