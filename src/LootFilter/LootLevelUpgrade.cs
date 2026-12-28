using System;
using System.Linq;

// Match the v1.28 T1 gear list independently of preset name, color and
// machine-local preset IDs. Other players' similar names are not enough.
internal static class LootLevelUpgrade
{
    internal const int Revision = 1;
    private const string FirstList = "ubHX1viKVusHOw1ncdbMzkvIhlzgZSvGJ7RupDeGvLg=";

    // Only save a matching draft. Mark new and unrelated profiles in memory
    // so the next ordinary save records that they have already been checked.
    internal static LootBook Upgrade(LootBook current, Action<LootBook> save, out int[] counts)
    {
        counts = new int[current.Profiles.Count];
        if (current.GearLevelRevision >= Revision) return current;
        var candidate = current.WithPresets(current.Presets);
        for (int i = 0; i < counts.Length; i++) counts[i] = Apply(candidate.Profiles[i]);
        if (!counts.Any(n => n > 0))
        {
            current.GearLevelRevision = Revision;
            return current;
        }
        candidate.GearLevelRevision = Revision;
        save(candidate);
        return candidate;
    }

    internal static int Apply(LootProfile profile)
    {
        var groups = profile.Rules.Where(p => p.Key.StartsWith("Gear:", StringComparison.Ordinal) &&
            !String.IsNullOrEmpty(p.Value.PresetId)).GroupBy(p => p.Value.PresetId);
        int count = 0;
        foreach (var group in groups)
        {
            string keys = String.Join("\n", group.Select(pair => pair.Key).OrderBy(key => key, StringComparer.Ordinal));
            if (FilterStore.Digest(keys) != FirstList) continue;
            foreach (var pair in group)
                if (UpgradeRule(pair.Value)) count++;
        }
        return count;
    }

    internal static bool UpgradeRule(LootRule rule)
    {
        if (rule.MinLevel != 82 || rule.Hidden || !rule.ProtectUniques || rule.QuietBelowLevel ||
            rule.Rarity != "Any" || rule.RarityLevels != null || rule.RarityTiers != null ||
            rule.Variants != LootVariant.Exceptional || rule.HideBelowTier != 0 ||
            rule.AlwaysShowTier != 5 || !rule.TierRequiresLevel) return false;
        rule.MinLevel = 81;
        return true;
    }
}
