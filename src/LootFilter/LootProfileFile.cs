using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Fields = System.Collections.Generic.Dictionary<string, object>;

// One editable profile, not the sender's book. Only the base's contents
// travel. Source IDs, output ownership and backup history are local.
internal sealed class LootProfileFile
{
    private const string Format = "Poe2 Overlay loot profile";
    private const int Version = 1, MaxBytes = 64 * 1024 * 1024;
    private readonly LootProfile profile;
    private readonly List<LootPreset> presets;
    private readonly string original;
    private Dictionary<string, byte[]> sounds;

    internal int RuleCount { get { return profile.Rules.Count; } }
    internal int UpgradedLevels { get; private set; }
    internal int PresetCount { get { return presets.Count; } }
    internal int SoundCount { get { return sounds.Count; } }
    internal bool Standalone { get { return original.Length == 0; } }

    private LootProfileFile(LootProfile profile, List<LootPreset> presets, string original)
    {
        this.profile = profile;
        this.presets = presets;
        this.original = original;
        if (String.IsNullOrWhiteSpace(profile.Name) || profile.Name.Length > 48 ||
            profile.Name != profile.Name.Trim() || profile.Name.Any(Char.IsControl))
            throw new IOException("Choose a profile name of up to 48 characters.");
        if (presets.Count > 512 || profile.Rules.Count > 16000)
            throw new IOException("This profile contains too many presets or rules.");
        LootBaseSnapshot.Validate(original);
        LootPreset.Validate(presets);
        var byId = presets.ToDictionary(p => p.Id);
        foreach (var pair in profile.Rules)
        {
            var rule = pair.Value;
            LootRules.Validate(pair.Key, rule);
            if (String.IsNullOrEmpty(rule.PresetId)) continue;
            LootPreset preset;
            if (!byId.TryGetValue(rule.PresetId, out preset))
                throw new IOException("A rule refers to a missing preset. Save the preset and export again.");
            preset.ApplyTo(rule);
        }
        // Exercise the actual catalog and generator before writing any files.
        string output = LootRules.Generate(FilterCatalog.Editor(original), profile.Rules, original);
        if (Encoding.UTF8.GetByteCount(output) >= FilterStore.MaxBytes)
            throw new IOException("This profile generates a filter that is too large.");
    }

    private IEnumerable<string> References()
    {
        return LootPresetFile.References(presets)
            .Concat(profile.Rules.Values.Where(r => r.CustomSound != "").Select(r => r.CustomSound))
            .Concat(LootBaseSnapshot.Sounds(original));
    }

    internal static void Save(string path, LootBook book, FilterStore store)
    {
        var selected = book.Profiles[book.Selected].Copy();
        var source = store.Sources().FirstOrDefault(s => s.Id.Equals(selected.Source, StringComparison.OrdinalIgnoreCase));
        var file = new LootProfileFile(selected, book.Presets.Select(LootPresetFile.Copy).ToList(),
            LootBaseSnapshot.Capture(source));
        var audio = LootShare.EncodeSounds(store.Root, file.References());
        LootShare.Write(path, ".poe2profile", MaxBytes, new {
            Format = Format, Version = Version, Name = selected.Name, Rules = selected.Rules,
            Presets = file.presets, Base = file.original, Sounds = audio, GearLevelRevision = LootLevelUpgrade.Revision
        });
    }

    private static int[] Rarities(Fields fields, string name)
    {
        object raw;
        if (!fields.TryGetValue(name, out raw)) throw LootShare.Invalid();
        if (raw == null) return null;
        var values = raw as object[];
        if (values == null || values.Length != LootRule.GearRarities.Length || values.Any(v => !(v is int)))
            throw LootShare.Invalid();
        return values.Cast<int>().ToArray();
    }

    private static LootRule ParseRule(Fields fields)
    {
        var rule = new LootRule {
            PresetId = LootShare.Field<string>(fields, "PresetId"),
            QuietBelowLevel = LootShare.Field<bool>(fields, "QuietBelowLevel"),
            TierRequiresLevel = LootShare.Field<bool>(fields, "TierRequiresLevel"),
            Variants = (LootVariant)LootShare.Field<int>(fields, "Variants"),
            ProtectUniques = LootShare.Field<bool>(fields, "ProtectUniques"),
            Hidden = LootShare.Field<bool>(fields, "Hidden"),
            BelowStack = LootShare.Field<bool>(fields, "BelowStack"),
            MinStack = LootShare.Field<int>(fields, "MinStack"),
            MinLevel = LootShare.Field<int>(fields, "MinLevel"),
            HideBelowTier = LootShare.Field<int>(fields, "HideBelowTier"),
            AlwaysShowTier = LootShare.Field<int>(fields, "AlwaysShowTier"),
            RarityTiers = Rarities(fields, "RarityTiers"),
            RarityLevels = Rarities(fields, "RarityLevels"),
            Rarity = LootShare.Field<string>(fields, "Rarity")
        };
        LootShare.ParseStyle(fields).CopyTo(rule, true);
        return rule;
    }

    internal static LootProfileFile Load(string path)
    {
        return LootShare.Read(path, MaxBytes, fields => {
            if (LootShare.Field<string>(fields, "Format") != Format || LootShare.Field<int>(fields, "Version") != Version)
                throw new IOException("Choose a supported .poe2profile export. Check for overlay updates.");
            var incoming = new LootProfile { Name = LootShare.Field<string>(fields, "Name") };
            foreach (var entry in LootShare.Field<Fields>(fields, "Rules"))
                incoming.Rules.Add(entry.Key, ParseRule(entry.Value as Fields));
            var styles = LootShare.Field<object[]>(fields, "Presets")
                .Select(p => LootPresetFile.ParsePreset(p as Fields, false)).ToList();
            var file = new LootProfileFile(incoming, styles, LootShare.Field<string>(fields, "Base"));
            if (!fields.ContainsKey("GearLevelRevision") ||
                LootShare.Field<int>(fields, "GearLevelRevision") < LootLevelUpgrade.Revision)
                file.UpgradedLevels = LootLevelUpgrade.Apply(incoming);
            file.sounds = LootShare.DecodeSounds(LootShare.Field<Fields>(fields, "Sounds"), file.References(), true);
            return file;
        });
    }

    internal string LocalName(LootBook current)
    {
        var taken = new HashSet<string>(current.Profiles.Select(p => p.Name.Trim()), StringComparer.OrdinalIgnoreCase);
        string name = profile.Name;
        for (int n = 2; taken.Contains(name); n++)
        {
            string suffix = " (" + n.ToString(CultureInfo.InvariantCulture) + ")";
            int length = Math.Min(48 - suffix.Length, profile.Name.Length);
            if (Char.IsHighSurrogate(profile.Name[length - 1])) length--;
            name = profile.Name.Substring(0, length).TrimEnd() + suffix;
        }
        return name;
    }

    internal LootBook Import(LootBook current, FilterStore store, Action<LootBook> save)
    {
        var created = new List<string>();
        try
        {
            var installed = LootShare.Install(store.Root, sounds, created);
            var incoming = profile.Copy();
            incoming.Name = LocalName(current);
            var styles = presets.Select(LootPresetFile.Copy).ToList();
            foreach (var style in styles.Select(p => p.Style).Concat(incoming.Rules.Values))
                if (style.CustomSound != "") style.CustomSound = installed[style.CustomSound];
            incoming.Source = LootBaseSnapshot.Install(store.Root, LootBaseSnapshot.Remap(original, installed), created);

            // Reuse identical local styles, keep both versions when they
            // differ, and remap links only inside the new profile.
            var merged = new LootPresetImport(current, styles, false);
            foreach (var rule in incoming.Rules.Values)
                if (rule.PresetId != "") rule.PresetId = merged.LocalIds[rule.PresetId];
            var staged = merged.Book;
            staged.Profiles.Add(incoming);
            staged.Selected = staged.Profiles.Count - 1;
            save(staged);
            return staged;
        }
        catch
        {
            LootShare.Rollback(created);
            throw;
        }
    }
}
