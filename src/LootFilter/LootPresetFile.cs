using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fields = System.Collections.Generic.Dictionary<string, object>;

// A portable bundle contains style copies and, optionally, their recordings.
// Opening one for review must never install files or update the editor.
internal sealed class LootPresetFile
{
    private const string Format = "Poe2 Overlay loot presets";
    private const int Version = 1, MaxPresets = 512;
    private const int MaxBytes = 48 * 1024 * 1024;
    private Dictionary<string, byte[]> sounds =
        new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
    internal List<LootPreset> Presets { get; private set; }
    internal int SoundCount { get { return sounds.Count; } }

    private LootPresetFile(List<LootPreset> presets) { Presets = presets; }

    internal static LootPreset Copy(LootPreset preset)
    {
        if (preset == null || !LootPreset.ValidName(preset.Name) || !LootRules.ValidStyle(preset.Style) ||
            (preset.Style.CustomSound != "" && !LootAlertFiles.ValidName(preset.Style.CustomSound)))
            throw new IOException("Invalid preset name, style or alert filename.");
        // Capture also strips unused effects and any subclass fields from a rule.
        var result = LootPreset.Capture(preset.Name, preset.Style, preset.Effects);
        result.Id = preset.Id;
        return result;
    }

    internal static IEnumerable<string> References(IEnumerable<LootPreset> presets)
    {
        return presets.Where(p => p.Effects && p.Style.CustomSound != "")
            .Select(p => p.Style.CustomSound).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static void CheckCount(int count)
    {
        if (count == 0) throw new IOException("No saved presets found. Choose a preset export or an editor backup.");
        if (count > MaxPresets) throw new IOException("Choose up to 512 presets per file.");
    }

    internal static void Save(string path, IEnumerable<LootPreset> presets, string root, bool includeSounds)
    {
        var copies = presets.Take(MaxPresets + 1).Select(Copy).ToList();
        CheckCount(copies.Count);
        LootPreset.Validate(copies);
        var audio = LootShare.EncodeSounds(root, includeSounds ? References(copies) : Enumerable.Empty<string>());
        LootShare.Write(path, ".poe2presets", MaxBytes,
            new { Format = Format, Version = Version, Presets = copies, Sounds = audio });
    }

    // Require the saved fields explicitly. Deserializing directly to LootStyle
    // would turn missing data into a plausible-looking default preset.
    internal static LootPreset ParsePreset(Fields fields, bool legacy)
    {
        var style = LootShare.Field<Fields>(fields, "Style");
        string id = legacy && !fields.ContainsKey("Id") ? "" : LootShare.Field<string>(fields, "Id");
        if (!legacy && id == "") throw LootShare.Invalid();
        return Copy(new LootPreset {
            Id = id, Name = LootShare.Field<string>(fields, "Name"), Effects = LootShare.Field<bool>(fields, "Effects"),
            Style = LootShare.ParseStyle(style)
        });
    }

    internal static LootPresetFile Load(string path)
    {
        return LootShare.Read(path, MaxBytes, fields => {
            bool legacy = !fields.ContainsKey("Format") && !fields.ContainsKey("Version") &&
                !fields.ContainsKey("Sounds") && fields.ContainsKey("Profiles") && fields["Profiles"] is object[];
            if (!legacy && (LootShare.Field<string>(fields, "Format") != Format || LootShare.Field<int>(fields, "Version") != Version))
                throw new IOException("Unsupported preset format or version. Check for overlay updates.");
            var entries = LootShare.Field<object[]>(fields, "Presets");
            CheckCount(entries.Length);
            var result = new LootPresetFile(entries.Select(e => ParsePreset(e as Fields, legacy)).ToList());
            LootPreset.Validate(result.Presets);
            if (!legacy) result.sounds = LootShare.DecodeSounds(LootShare.Field<Fields>(fields, "Sounds"),
                References(result.Presets), false);
            return result;
        });
    }

    internal LootPresetFile Select(IEnumerable<LootPreset> selected)
    {
        var items = new HashSet<LootPreset>(selected);
        if (!items.IsSubsetOf(Presets)) throw LootShare.Invalid();
        var result = new LootPresetFile(Presets.Where(items.Contains).ToList());
        foreach (string name in References(result.Presets))
        {
            byte[] data;
            if (sounds.TryGetValue(name, out data)) result.sounds.Add(name, data);
        }
        return result;
    }

    internal int MissingSounds(string root)
    {
        return References(Presets).Count(name => !sounds.ContainsKey(name) && !LootShare.SoundExists(root, name));
    }

    internal List<LootPreset> InstallSounds(string root, List<string> created)
    {
        var copies = Presets.Select(Copy).ToList();
        var installed = LootShare.Install(root, sounds, created);
        foreach (var preset in copies)
        {
            string name;
            if (installed.TryGetValue(preset.Style.CustomSound, out name)) preset.Style.CustomSound = name;
        }
        return copies;
    }
}
