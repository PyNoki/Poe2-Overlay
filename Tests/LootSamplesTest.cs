using System;
using System.Linq;

internal static class LootSamplesTest
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Loot samples: " + message);
    }

    internal static void Run()
    {
        var entries = FilterCatalog.Editor(null).Concat(new[] { new FilterEntry {
            Name = "Missing Base", Key = "Missing Base", Category = "Unavailable" } }).ToArray();
        const string examples =
            "Show\n    BaseType == \"Gold\"\n    StackSize >= 4000\n    SetTextColor 250 0 0\n" +
            "Show # single drops\n    BaseType == \"Gold\" \"Regal Shard\" # group\n" +
            "    StackSize >= 1\n    SetFontSize 42\n    SetTextColor 0 8 204 210\n" +
            "    SetBorderColor 192 255 16\n    SetBackgroundColor 10 15 20 180\n" +
            "    PlayEffect Blue Temp\n    MinimapIcon 0 Orange Triangle\n" +
            "    PlayAlertSound 6 104\n    DisableDropSound\n" +
            "Show\n    Rarity Unique\n    BaseType == \"Heavy Belt\"\n    SetFontSize 45\n" +
            "Show\n    BaseType == \"Heavy Belt\"\n    Rarity > Rare\n    SetTextColor 0 0 0\n" +
            "Show\n    Rarity Normal Magic Rare\n    ItemLevel >= 77\n    BaseType == \"Heavy Belt\"\n" +
            "    PlayAlertSound 5\n    SetFontSize 34\n    CustomAlertSound \"Ignored.mp3\" 300\n" +
            "Show\n    BaseType == \"Uncut Skill Gem\"\n    GemLevel = 19\n    SetFontSize 39\n";
        var samples = LootSamples.Read(examples, entries);
        Check(samples.Count == 4 && samples["Uncut Skill Gem (Level 19)"].FontSize == 39,
            "exact groups and single gem level");
        var gold = samples["Gold"];
        Check(gold.FontSize == 42 && gold.TextColor == "#0008CC" && gold.BorderColor == "#C0FF10" &&
            gold.BackgroundColor == "#0A0F14" && gold.MinStack == 1 && !gold.BelowStack,
            "single-stack preference and RGB");
        Check(gold.Beam == "Blue" && gold.IconColor == "Orange" && gold.Icon == "Triangle" &&
            gold.Sound == 6 && gold.Volume == 104 && gold.Mute, "supported visual and audio fields");
        gold.FontSize = 21;
        Check(samples["Regal Shard"].FontSize == 42, "multi-name suggestions must be independent");
        var belt = samples["Gear:Heavy Belt"];
        Check(belt.FontSize == 34 && belt.Sound == 5 && belt.Volume == 50 && belt.CustomSound == "" &&
            belt.Rarity == "Any" && belt.MinLevel == 1, "ignore uniques, conditions and custom sound paths");
        foreach (var pair in samples) LootRules.Validate(pair.Key, pair.Value);

        const string ignored =
            "# Show\nBaseType == \"Gold\"\nSetFontSize 45\n" +
            "Show\n    Class == \"Belts\"\n    SetFontSize 45\n" +
            "Hide\n    BaseType == \"Divine Orb\"\n    SetFontSize 45\n" +
            "Show\n    BaseType \"Regal Shard\"\n    SetFontSize 45\n" +
            "Show\n    BaseType == \"Heavy Belt\"\n    Rarity == Unique\n    SetFontSize 45\n" +
            "Show\n    BaseType == \"Gold\"\n    SetFontSize 46\n    SetTextColor -1 0 0\n" +
            "    SetBorderColor 255 0 0 300\n    SetBackgroundColor 0 32\n    PlayAlertSound 17 20\n" +
            "    PlayAlertSound 1 302\n    MinimapIcon 2 Blue Invalid\n    PlayEffect Sunset\n" +
            "    CustomAlertSoundOptional \"Skipped.wav\" 150\n" +
            "Show\n    BaseType == \"Missing Base\"\n    SetFontSize 30\n";
        Check(LootSamples.Read(ignored, entries).Count == 0 && LootSamples.Read(null, entries).Count == 0,
            "no speculative samples from unsupported or incomplete blocks");
        Console.WriteLine("PASS  Exact base-style samples, stack selection, visual fields and alert limits.");
    }
}
