using System;
using System.Collections.Generic;
using System.Linq;

// A preset owns appearance. Apply level changes to its current links only,
// keeping explicit rarity levels and any independent unique rules intact.
internal static class LootPresetLevels
{
    internal static bool IsShownGear(KeyValuePair<string, LootRule> pair)
    {
        return pair.Key.StartsWith("Gear:", StringComparison.OrdinalIgnoreCase) && !pair.Value.Hidden;
    }

    private static IEnumerable<LootRule> Targets(LootProfile profile, string[] ids, int level, bool requireTierLevel)
    {
        if (level < 1 || level > 100) throw new ArgumentOutOfRangeException("level");
        var selected = new HashSet<string>(ids.Where(id => !String.IsNullOrEmpty(id)), StringComparer.Ordinal);
        foreach (var pair in profile.Rules)
        {
            var rule = pair.Value;
            if (!IsShownGear(pair) || !selected.Contains(rule.PresetId)) continue;
            if (rule.MinLevel != level || (requireTierLevel && rule.AlwaysShowTier != 0 && !rule.TierRequiresLevel))
                yield return rule;
        }
    }

    internal static int Count(LootProfile profile, string[] ids, int level, bool requireTierLevel)
    {
        return Targets(profile, ids, level, requireTierLevel).Count();
    }

    internal static int Set(LootProfile profile, string[] ids, int level, bool requireTierLevel)
    {
        int count = 0;
        foreach (var rule in Targets(profile, ids, level, requireTierLevel))
        {
            rule.MinLevel = level;
            if (requireTierLevel && rule.AlwaysShowTier != 0)
            {
                rule.TierRequiresLevel = true;
                rule.QuietBelowLevel = false;
            }
            count++;
        }
        return count;
    }
}
