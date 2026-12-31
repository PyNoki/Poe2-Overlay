using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// Exercise the same offline editor paths as the application, with a private
// temporary filter directory and no dependency on PoE2, a league or a feed.
internal static class LootRulesTest
{
    private const string BaseText = "# PoE2 Shop Desk managed PoE2 loot filter\nShow\n    BaseType == \"Divine Orb\"\n" +
        "    SetBorderColor 200 60 120\n    PlayAlertSound 1 50\n\nHide\n";

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Loot editor: " + message);
    }

    private static void Reject(Action action, string message)
    {
        try { action(); }
        catch (IOException) { return; }
        throw new InvalidOperationException("Loot editor accepted " + message);
    }

    private static void Rules()
    {
        var entries = FilterCatalog.Editor(null);
        var rules = new LootProfile().Rules;
        rules["Divine Orb"] = new LootRule { Hidden = true, Sound = 9, Icon = "Circle" };
        var hidden = LootRules.Generate(entries, rules, BaseText).Replace("\r", "");
        Check(hidden.EndsWith("Hide\n    BaseType == \"Divine Orb\"\n    DisableDropSound\n\n" +
            LootRules.Boundary + "\n" + BaseText, StringComparison.Ordinal),
            "hide must stop matching before original styles and alerts");
        rules.Remove("Divine Orb");
        var restored = LootRules.Generate(entries, rules, BaseText).Replace("\r", "");
        Check(restored.EndsWith(LootRules.Boundary + "\n" + BaseText, StringComparison.Ordinal) &&
            restored.IndexOf("BaseType", StringComparison.Ordinal) > restored.IndexOf(LootRules.Boundary, StringComparison.Ordinal),
            "restore defers to the original styled rule");
        rules["Divine Orb"] = new LootRule { MinStack = 2, FontSize = 45, TextColor = "#1A2bff",
            Beam = "Purple", Icon = "Star", IconColor = "Cyan", Sound = 16, Volume = 300, Mute = true };
        rules["Gold"] = new LootRule { Hidden = true, MinStack = 12000, BelowStack = true, Sound = 3 };
        rules["Gear:Heavy Belt"] = new LootRule { Rarity = "Magic", MinLevel = 80 };
        rules["Uncut Skill Gem (Level 18)"] = new LootRule { CustomSound = "Lucky drop.WAV", Volume = 84 };
        rules["Waystone (Tier 15)"] = new LootRule { Hidden = true };
        var text = LootRules.Generate(entries, rules, BaseText).Replace("\r", "");
        Check(text.StartsWith(LootRules.Banner, StringComparison.Ordinal) &&
            text.EndsWith(LootRules.Boundary + "\n" + BaseText, StringComparison.Ordinal), "manual rules before intact base");
        Check(text.Contains("Show\n    BaseType == \"Divine Orb\"\n    StackSize >= 2\n    DisableDropSound") &&
            text.Contains("SetFontSize 45\n    SetTextColor 26 43 255 255") &&
            text.Contains("PlayEffect Purple\n    MinimapIcon 1 Cyan Star\n    PlayAlertSound 16 300"), "style and stack");
        Check(text.Contains("Hide\n    BaseType == \"Gold\"\n    StackSize < 12000\n    DisableDropSound\n\n") &&
            !text.Contains("PlayAlertSound 3 "), "hidden stack and muted sound");
        Check(text.Contains("BaseType == \"Heavy Belt\"\n    Rarity Magic\n    ItemLevel >= 80") &&
            text.Contains("BaseType == \"Uncut Skill Gem\"\n    GemLevel 18") &&
            text.Contains("CustomAlertSoundOptional \"Lucky drop.WAV\" 84"), "gear, gem and custom sound");
        Check(text.Contains("Class == \"Waystones\"\n    WaystoneTier = 15\n    Rarity <= Rare") &&
            entries.Count(e => e.Category == "Waystones") == 16, "waystone tier bounds and unique exclusion");
        rules.Clear();
        rules["Gear:Heavy Belt"] = new LootRule { Hidden = true };
        text = LootRules.Generate(entries, rules, "").Replace("\r", "");
        Check(text.Contains("Hide\n    BaseType == \"Heavy Belt\"\n    Rarity <= Rare") &&
            !text.Contains("UnidentifiedItemTier") && text.EndsWith("\nShow\n", StringComparison.Ordinal),
            "standalone allows unmatched items and protects uniques without a cutoff");
        GearTiers(entries);
        GearLevels(entries);
        TrialKeys();
        Tablets();
        LootGearMatchTest.CheckLevels(entries);
        foreach (var bad in new[] { new LootRule { FontSize = 46 }, new LootRule { Rarity = "Unique" },
            new LootRule { Variants = LootVariant.Unknown }, new LootRule { Variants = (LootVariant)9 },
            new LootRule { RarityTiers = new[] { 1, 1 } }, new LootRule { RarityTiers = new[] { 0, 0, 0 } },
            new LootRule { RarityTiers = new[] { 1, 1, 6 } }, new LootRule { RarityTiers = new[] { 1, -2, 1 } },
            new LootRule { RarityLevels = new[] { 0, 82 } }, new LootRule { RarityLevels = new[] { -1, 0, 0 } },
            new LootRule { RarityLevels = new[] { 1, 82, 101 } },
            new LootRule { Rarity = "Magic", RarityTiers = new[] { 1, 1, 1 } },
            new LootRule { HideBelowTier = 3, RarityTiers = new[] { 1, 1, 3 } },
            new LootRule { AlwaysShowTier = 1 }, new LootRule { AlwaysShowTier = 6 },
            new LootRule { AlwaysShowTier = 5, QuietBelowLevel = true, TierRequiresLevel = true },
            new LootRule { MinStack = 2 }, new LootRule { MinLevel = 101 }, new LootRule { BelowStack = true },
            new LootRule { Sound = 17 }, new LootRule { Volume = 301 }, new LootRule { Beam = "Red\nHide" },
            new LootRule { Icon = "Dummy" }, new LootRule { TextColor = "#ff00ff\nHide" } })
        {
            rules["Gear:Heavy Belt"] = bad;
            Reject(() => LootRules.Generate(entries, rules, ""), "invalid condition or style");
        }
        rules.Clear();
        rules["No Such Base"] = new LootRule { Hidden = true };
        Reject(() => LootRules.Generate(entries, rules, ""), "an unavailable override");
        foreach (var bad in new[] { null, "", ".wav", "a.wav;b.wav", @"..\a.mp3", "a\".mp3", "a#b.mp3",
            "test.ogg", "a\nHide.mp3", @"C:\a.mp3", "child/a.wav" })
            Check(!LootRules.SoundName(bad), "unsafe custom sound");
    }

    private static void TrialKeys()
    {
        const string source = "Show\n    Class == \"Quest Items\"\n    BaseType == \"Chimeral Inscribed Ultimatum\" \"Balbala's Barya\"\n\n" +
            "Show\n    Rarity Normal\n    BaseType == \"Inscribed Ultimatum\" \"Djinn Barya\"\n";
        var entries = FilterCatalog.Editor(source);
        Check(!entries.Any(e => e.Name == "Chimeral Inscribed Ultimatum" || e.Name == "Balbala's Barya"),
            "quest items in the source stay outside the trial key catalog");
        var rules = new LootProfile().Rules;
        foreach (var key in entries.Where(e => e.Category == "Trial Keys"))
            rules[key.Key] = new LootRule { Hidden = key.Key == "Inscribed Ultimatum" };
        Check(rules.Count >= 6 && rules.ContainsKey("Inscribed Ultimatum") && rules.ContainsKey("Djinn Barya"),
            "a source rarity constraint cannot reclassify trial keys as gear");
        string text = LootRules.Generate(entries, rules, source).Replace("\r", "");
        foreach (var pair in rules)
        {
            string action = pair.Value.Hidden ? "Hide" : "Show";
            Check(text.Contains(action + "\n    BaseType == \"" + pair.Key + "\"\n    Rarity <= Rare\n") &&
                LootGearMatchTest.First(text, pair.Key, "Unique", 80, 0) == "Base",
                "exact trial key override preserves unique drops for " + pair.Key);
        }
        Check(text.EndsWith(LootRules.Boundary + "\n" + source, StringComparison.Ordinal),
            "trial key overrides preserve the original quest rules");
        rules["Inscribed Ultimatum"].MinStack = 2;
        Reject(() => LootRules.Generate(entries, rules, source), "trial key stack count");
    }

    private static void Tablets()
    {
        const string source = "Show\n    Rarity Normal\n    BaseType == \"Irradiated Tablet\" \"Unverified Tablet\" \"The Grand Project\"\n";
        var entries = FilterCatalog.Editor(source);
        Check(!entries.Any(e => e.Name == "Unverified Tablet" || e.Name == "The Grand Project"),
            "a source cannot add an unknown tablet or a unique title as gear");
        foreach (string name in new[] { "Abyss Tablet", "Breach Tablet", "Delirium Tablet", "Expedition Tablet",
            "Irradiated Tablet", "Overseer Tablet", "Ritual Tablet", "Temple Tablet" })
        {
            var tablet = entries.Single(e => e.Name == name);
            Check(tablet.Key == name && tablet.Category == "Tablets" && !tablet.Gear && !tablet.Stackable,
                "independent non-gear tablet base " + name);
            var rules = new LootProfile().Rules;
            rules[name] = new LootRule { Hidden = true };
            string ordinary = LootRules.Generate(entries, rules, source);
            Check(LootGearMatchTest.First(ordinary, name, "Unique", 80, null) == "Base", "ordinary Hide protects unique " + name);
            rules["Unique:" + name] = new LootRule { Sound = 6 };
            string both = LootRules.Generate(entries, rules, source);
            foreach (string rarity in new[] { "Normal", "Magic", "Rare", "Unique" })
                Check(LootGearMatchTest.First(both, name, rarity, 80, null) == (rarity == "Unique" ? "Show" : "Hide"),
                    "separate rule for " + rarity + " " + name);
            string other = name == "Irradiated Tablet" ? "Breach Tablet" : "Irradiated Tablet";
            Check(LootGearMatchTest.First(both, other, "Unique", 80, null) == "Base", "unrelated unique " + other);
            rules.Remove(name);
            rules["Unique:" + name].Hidden = true;
            string unique = LootRules.Generate(entries, rules, source);
            Check(LootGearMatchTest.First(unique, name, "Unique", 80, null, identified: false) == "Hide" &&
                LootGearMatchTest.First(unique, name, "Rare", 80, null) == "Base", "unique-only Hide for " + name);
        }
        var invalid = new LootProfile().Rules;
        invalid["Irradiated Tablet"] = new LootRule { MinStack = 2 };
        Reject(() => LootRules.Generate(entries, invalid, source), "tablet stack count");
        invalid["Irradiated Tablet"] = new LootRule { MinLevel = 80 };
        Reject(() => LootRules.Generate(entries, invalid, source), "tablet gear minimum");
    }

    private static void GearLevels(FilterEntry[] entries)
    {
        var rules = new LootProfile().Rules;
        var dagger = new LootRule { MinLevel = 82, Sound = 6 };
        rules["Gear:Storm Dagger"] = dagger;
        const string match = "\n    BaseType == \"Storm Dagger\"\n    Rarity <= Rare\n";
        const string permissive = "Show\n    BaseType == \"Storm Dagger\"\n\nShow\n";
        var text = LootRules.Generate(entries, rules, permissive).Replace("\r", "");
        Check(text.Contains("Hide" + match + "    ItemLevel < 82\n    DisableDropSound\n\nShow" + match +
            "    ItemLevel >= 82\n    SetFontSize") &&
            text.EndsWith("    PlayAlertSound 6 150\n\n" + LootRules.Boundary + "\n" + permissive,
                StringComparison.Ordinal), "the lower-level hide stops a permissive base from showing an ilvl 80 Storm Dagger");

        dagger.Hidden = true;
        text = LootRules.Generate(entries, rules, permissive).Replace("\r", "");
        Check(!text.Contains("ItemLevel <") && text.Contains("Hide" + match +
            "    ItemLevel >= 82\n    DisableDropSound"), "explicit Hide still targets the matching level range");
        dagger.Hidden = false;
        dagger.MinLevel = 1;
        text = LootRules.Generate(entries, rules, "").Replace("\r", "");
        Check(!text.Contains("ItemLevel") && !text.Contains("Hide\n") && text.Contains("Show" + match),
            "resetting the minimum removes the lower-level hide");
        dagger.SetRarityLevel(1, 100);
        dagger.SetRarityLevel(1, 0);
        Check(dagger.RarityLevels == null && LootRules.Generate(entries, rules, "").Replace("\r", "") == text,
            "clearing the last level override restores the original single rule");
    }

    private static void GearTiers(FilterEntry[] entries)
    {
        var rules = new LootProfile().Rules;
        var trap = new LootRule { Hidden = true, HideBelowTier = 3, MinLevel = 82, Beam = "Blue", Sound = 8 };
        rules["Gear:Refined Trap"] = trap;
        var hidden = LootRules.Generate(entries, rules, BaseText).Replace("\r", "");
        const string scope = "Hide\n    BaseType == \"Refined Trap\"\n    Rarity <= Rare\n";
        const string mute = "\n    DisableDropSound\n\n";
        Check(hidden.EndsWith(scope + "    ItemLevel < 82" + mute + scope + "    Identified True" + mute +
            scope + "    UnidentifiedItemTier <= 2" + mute + LootRules.Boundary + "\n" + BaseText,
            StringComparison.Ordinal), "hide below either minimum while leaving qualifying drops and uniques to the base filter");

        trap.Hidden = false;
        trap.Rarity = "Rare";
        const string constraints = "\n    BaseType == \"Refined Trap\"\n    Rarity Rare\n    ItemLevel >= 82\n";
        foreach (int tier in new[] { 2, 3, 4, 5 })
        {
            trap.HideBelowTier = tier;
            var text = LootRules.Generate(entries, rules, BaseText).Replace("\r", "");
            const string reject = "Hide\n    BaseType == \"Refined Trap\"\n    Rarity Rare\n";
            Check(text.Contains(reject + "    ItemLevel < 82\n    DisableDropSound\n\nShow" + constraints +
                "    UnidentifiedItemTier >= " + tier + "\n    SetFontSize 38\n") &&
                text.Contains("PlayEffect Blue\n    PlayAlertSound 8 150\n\n" + reject +
                "    DisableDropSound\n\n" + LootRules.Boundary),
                "show eligible gear first and hide the rest of this rarity, including untiered drops, at T" + tier);
        }
        foreach (int invalid in new[] { -1, 1, 6 })
        {
            trap.HideBelowTier = invalid;
            Reject(() => LootRules.Generate(entries, rules, ""), "invalid gear cutoff " + invalid);
        }
        rules.Clear();
        rules["Divine Orb"] = new LootRule { HideBelowTier = 3 };
        Reject(() => LootRules.Generate(entries, rules, ""), "a gear cutoff on currency");
        rules["Divine Orb"] = new LootRule { RarityTiers = new[] { 1, 1, 3 } };
        Reject(() => LootRules.Generate(entries, rules, ""), "an independent rarity on currency");
        rules["Divine Orb"] = new LootRule { RarityLevels = new[] { 0, 83, 85 } };
        Reject(() => LootRules.Generate(entries, rules, ""), "per-rarity levels on currency");
        rules["Divine Orb"] = new LootRule { AlwaysShowTier = 3 };
        Reject(() => LootRules.Generate(entries, rules, ""), "tier exception on currency");
        rules["Divine Orb"] = new LootRule { TierRequiresLevel = true };
        Reject(() => LootRules.Generate(entries, rules, ""), "tier exception level mode on currency");
        rules["Divine Orb"] = new LootRule { Variants = LootVariant.Superior };
        Reject(() => LootRules.Generate(entries, rules, ""), "gear variants on currency");
        rules["Divine Orb"] = new LootRule { ProtectUniques = false };
        Reject(() => LootRules.Generate(entries, rules, ""), "unique gear toggle on currency");
    }

    private static void Presets(string root)
    {
        Directory.CreateDirectory(root);
        var store = new FilterStore(root, Path.Combine(root, "drafts.json"));
        var library = new LootLibrary(store);
        File.WriteAllText(store.StatePath, "{\"Profiles\":[{\"Rules\":{\"Gold\":{\"MinStack\":300," +
            "\"TextColor\":\"#ABCDEF\",\"Sound\":8},\"Gear:Knight Armour\":{\"MinLevel\":82,\"AlwaysShowTier\":4}}}]}");
        var book = library.Load();
        var gold = book.Profiles.Single().Rules["Gold"];
        var armour = book.Profiles.Single().Rules["Gear:Knight Armour"];
        Check(book.Presets.Count == 0 && gold.TextColor == "#ABCDEF" && gold.Sound == 8 && gold.MinStack == 300 &&
            armour.MinLevel == 82 && armour.Variants == LootVariant.All && armour.ProtectUniques &&
            !armour.TierRequiresLevel && !armour.QuietBelowLevel && armour.AlwaysShowTier == 4,
            "older drafts retain styles, unique protection, all variants and unrestricted tier exceptions");

        var source = new LootRule { FontSize = 43, TextColor = "#CDEF12", BorderColor = "#123456",
            BackgroundColor = "#654321", Beam = "Pink", Icon = "Star", IconColor = "Red", CustomSound = "Bell.wav",
            Volume = 95, Mute = true, MinStack = 15 };
        book.Presets.Add(LootPreset.Capture("  My drop  ", source, true));
        book.Presets.Add(LootPreset.Capture("My colors", source, false));
        source.TextColor = "#FFFFFF";
        source.CustomSound = "";
        book.Profiles.Add(new LootProfile { Name = "Maps" });
        book.Selected = 1;
        library.Save(book);
        book = new LootLibrary(store).Load();
        Check(book.Selected == 1 && book.Presets.Count == 2 && !File.Exists(store.Output),
            "presets survive reopening on another profile without publishing");
        var full = book.Presets.Single(p => p.Name == "My drop");
        var colors = book.Presets.Single(p => p.Name == "My colors");
        gold = book.Profiles[0].Rules["Gold"];
        colors.ApplyTo(gold);
        Check(gold.TextColor == "#CDEF12" && gold.BorderColor == "#123456" && gold.BackgroundColor == "#654321" &&
            gold.FontSize == 43 && gold.MinStack == 300 && gold.Sound == 8 && gold.CustomSound == "" &&
            gold.Beam == "None" && gold.Icon == "None" && !gold.Mute, "label preset keeps stack, effects and audio");
        var dagger = new LootRule { MinLevel = 82, RarityTiers = new[] { 1, 2, 0 }, AlwaysShowTier = 3, Sound = 6 };
        dagger.SetRarityLevel(1, 80);
        dagger.Variants = LootVariant.Superior | LootVariant.Exceptional;
        colors.ApplyTo(dagger);
        Check(dagger.Variants == (LootVariant.Superior | LootVariant.Exceptional), "label preset keeps gear variants");
        full.ApplyTo(dagger);
        Check(dagger.Sound == 0 && dagger.CustomSound == "Bell.wav" && dagger.Mute && dagger.Volume == 95 &&
            dagger.Beam == "Pink" && dagger.Icon == "Star" && dagger.IconColor == "Red" && dagger.TextColor == "#CDEF12" &&
            dagger.MinLevel == 82 && dagger.AlwaysShowTier == 3 && dagger.RarityTiers.SequenceEqual(new[] { 1, 2, 0 }) &&
            dagger.MinStack == 1 && dagger.LevelFor(1) == 80 && dagger.Variants == (LootVariant.Superior | LootVariant.Exceptional),
            "full preset snapshots effects without copying conditions");
        LootPreset.Capture("Reset", new LootRule(), true).ApplyTo(dagger);
        Check(dagger.CustomSound == "" && dagger.Sound == 0 && !dagger.Mute && dagger.Beam == "None" &&
            dagger.Icon == "None", "a silent preset clears previous effects");
        foreach (var preset in LootPreset.Colors.Concat(LootPreset.Full))
        {
            var target = new LootRule();
            preset.ApplyTo(target);
            LootRules.Validate("Gold", target);
        }

        book.Selected = 0;
        Check(library.Apply(book) && !File.ReadAllText(store.Output).Contains("Bell.wav"),
            "an unused preset can reference a missing local alert");
        foreach (string name in new[] { "", "a\nb", new string('x', 33), "MY DROP", "divine", LootPreset.Colors[0].Name })
        {
            book.Presets.Add(new LootPreset { Name = name, Style = new LootStyle() });
            Reject(() => library.Save(book), "invalid or duplicate preset name");
            book.Presets.RemoveAt(book.Presets.Count - 1);
        }
        full.Style.CustomSound = @"..\unsafe.wav";
        Reject(() => library.Save(book), "unsafe saved preset sound");
        Check(library.Load().Presets.Count == 2, "invalid preset saves leave the previous library readable");
    }

    private static void Files(string root)
    {
        var store = new FilterStore(root, Path.Combine(root, "drafts.json"));
        string original = Path.Combine(root, "Shop Desk.filter");
        string config = Path.Combine(root, "poe2_production_Config.ini");
        string backup = store.Output + ".bak";
        File.WriteAllText(original, BaseText);
        File.WriteAllText(config, "item_filter=\"Shop Desk.filter\"");
        var library = new LootLibrary(store);
        var book = library.Load();
        var profile = book.Profiles.Single();
        Check(profile.Source == "local:Shop Desk" && !File.Exists(store.StatePath) && !File.Exists(store.Output),
            "active base without writes");
        profile.Rules["Divine Orb"] = new LootRule { Sound = 4 };
        profile.Rules["Gear:Refined Trap"] = new LootRule { Hidden = true, MinLevel = 80, RarityLevels = new[] { 0, 82, 85 } };
        var copy = profile.Copy();
        copy.Name = "Maps";
        copy.Rules["Divine Orb"].Sound = 5;
        copy.Rules["Gear:Refined Trap"].HideBelowTier = 3;
        copy.Rules["Gear:Refined Trap"].TierRequiresLevel = true;
        copy.Rules["Gear:Refined Trap"].SetRarityLevel(2, 0);
        copy.Rules["Gear:Refined Trap"].Variants = LootVariant.Plain | LootVariant.Exceptional;
        book.Profiles.Add(copy);
        book.Selected = 1;
        library.Save(book);
        book = library.Load();
        Check(book.Profiles.Count == 2 && book.Selected == 1 && book.Profiles[0].Rules["divine orb"].Sound == 4 &&
            !File.Exists(store.Output), "drafts, deep copy and selection");
        Check(book.Profiles[0].Rules["Gear:Refined Trap"].HideBelowTier == 0 &&
            book.Profiles[1].Rules["Gear:Refined Trap"].HideBelowTier == 3, "each profile keeps its own gear cutoff");
        var originalTrap = book.Profiles[0].Rules["Gear:Refined Trap"];
        var copiedTrap = book.Profiles[1].Rules["Gear:Refined Trap"];
        Check(!originalTrap.TierRequiresLevel && copiedTrap.TierRequiresLevel && copiedTrap.AlwaysShowTier == 0,
            "each profile retains its tier level setting while OR show is off");
        Check(originalTrap.Variants == LootVariant.All && copiedTrap.Variants == (LootVariant.Plain | LootVariant.Exceptional),
            "gear variants survive a save independently in each profile");
        Check(originalTrap.LevelFor(0) == 80 && originalTrap.LevelFor(1) == 82 && originalTrap.LevelFor(2) == 85 &&
            copiedTrap.LevelFor(1) == 82 && copiedTrap.LevelFor(2) == 80, "independent level overrides after saving profiles");
        Check(library.Apply(book) && !library.Apply(library.Load()), "initial apply and unchanged apply");
        string first = File.ReadAllText(store.Output);
        Check(first.Contains("PlayAlertSound 5 150") && first.Contains("UnidentifiedItemTier <= 2") && !File.Exists(backup) &&
            !store.Sources().Any(s => s.Path == store.Output), "selected profile only and output excluded");
        book.Selected = 0;
        using (var reader = new FileStream(store.Output, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Reject(() => library.Apply(book), "persistent file lock");
            Check(library.Load().OutputHash == FilterStore.Digest(first) && File.ReadAllText(store.Output) == first,
                "a locked filter keeps its original ownership record and contents");
            var release = new System.Threading.Thread(() => {
                System.Threading.Thread.Sleep(100);
                reader.Dispose();
            });
            release.Start();
            try { Check(library.Apply(book), "recover from a temporary file lock"); }
            finally { release.Join(); }
        }
        Check(File.ReadAllText(backup) == first, "atomic version backup");
        string second = File.ReadAllText(store.Output);
        Check(second.Contains("PlayAlertSound 4 150") && File.ReadAllText(original) == BaseText &&
            File.ReadAllText(config) == "item_filter=\"Shop Desk.filter\"", "source and game config untouched");
        book.Profiles[0].Rules["Divine Orb"].CustomSound = "Ping.mp3";
        Reject(() => library.Apply(book), "missing custom sound");
        File.WriteAllBytes(Path.Combine(root, "Ping.mp3"), new byte[] { 0 });
        Check(library.Apply(book) && File.ReadAllText(backup) == second &&
            File.ReadAllText(store.Output).Contains("CustomAlertSoundOptional \"Ping.mp3\""), "custom alert and backup rotation");

        string last = File.ReadAllText(store.Output);
        File.WriteAllText(backup, "unrelated");
        book.Selected = 1;
        Reject(() => library.Apply(book), "unrelated backup");
        Check(File.ReadAllText(backup) == "unrelated" && File.ReadAllText(store.Output) == last, "backup edit protection");
        File.WriteAllText(backup, second);
        File.AppendAllText(store.Output, "# manual edit");
        Reject(() => library.Apply(book), "edited output");
        Check(File.ReadAllText(store.Output) == last + "# manual edit", "external edit protection");

        string addon = Path.Combine(root, "Addon.filter");
        File.WriteAllText(original, "Import \"Addon.filter\"\nShow\n");
        File.WriteAllText(addon, "Import \"Poe2 Overlay.filter\" Optional\n");
        var source = store.Sources().First(s => s.Path == original);
        Reject(() => FilterStore.ReadSource(source), "indirect output import");
        File.WriteAllText(addon, "Import \"Shop Desk.filter\"\n");
        Reject(() => FilterStore.ReadSource(source), "import cycle");
        File.WriteAllText(addon, "Import \"Missing.filter\" Optional\nShow\n");
        Check(FilterStore.ReadSource(source) == File.ReadAllText(original), "valid imports must remain intact");
        File.WriteAllText(addon, "Import \"../Outside.filter\" Optional\n");
        Reject(() => FilterStore.ReadSource(source), "escaping import");

        string online = Path.Combine(root, "OnlineFilters");
        Directory.CreateDirectory(online);
        File.WriteAllText(Path.Combine(online, "good"), "#name:Map filter\n#realm:poe2\n#errors:\n" + BaseText);
        File.WriteAllText(Path.Combine(online, "bad"), "#name:Other\n#realm:poe2\n#errors:1\nShow\n");
        var cached = store.Sources().Single(s => s.Id.StartsWith("online:"));
        Check(cached.Id == "online:good" && FilterStore.ReadSource(cached) == BaseText, "cached PoE2 subscriptions");
    }

    internal static void Run()
    {
        Rules();
        string root = Path.Combine(Path.GetTempPath(), "Poe2Loot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Presets(Path.Combine(root, "presets"));
            Files(root);
        }
        finally
        {
            foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) File.Delete(file);
            foreach (string dir in Directory.GetDirectories(root)) Directory.Delete(dir);
            Directory.Delete(root);
        }
        Console.WriteLine("PASS  Offline loot rules, presets, profiles, imports, sounds, backups and edit protection.");
    }
}
