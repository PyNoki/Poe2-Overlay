using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using Fields = System.Collections.Generic.Dictionary<string, object>;

// A portable bundle contains style copies and, optionally, their recordings.
// Opening one for review must never install files or update the editor.
internal sealed class LootPresetFile
{
    private const string Format = "Poe2 Overlay loot presets";
    private const int Version = 1, MaxPresets = 512;
    private const int MaxAudio = 32 * 1024 * 1024, MaxBytes = 48 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    private readonly Dictionary<string, byte[]> sounds =
        new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
    internal List<LootPreset> Presets { get; private set; }
    internal int SoundCount { get { return sounds.Count; } }

    private LootPresetFile(List<LootPreset> presets) { Presets = presets; }

    private static LootPreset Copy(LootPreset preset)
    {
        if (preset == null || !LootPreset.ValidName(preset.Name) || !LootRules.ValidStyle(preset.Style) ||
            (preset.Style.CustomSound != "" && !LootAlertFiles.ValidName(preset.Style.CustomSound)))
            throw new IOException("Invalid preset name, style or alert filename.");
        // Capture also strips unused effects and any subclass fields from a rule.
        var result = LootPreset.Capture(preset.Name, preset.Style, preset.Effects);
        result.Id = preset.Id;
        return result;
    }

    private static IEnumerable<string> References(IEnumerable<LootPreset> presets)
    {
        return presets.Where(p => p.Effects && p.Style.CustomSound != "")
            .Select(p => p.Style.CustomSound).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static void CheckCount(int count)
    {
        if (count == 0) throw new IOException("No saved presets found. Choose a preset export or an editor backup.");
        if (count > MaxPresets) throw new IOException("Choose up to 512 presets per file.");
    }

    private static void CheckTotal(int total)
    {
        if (total > MaxAudio) throw new IOException("Use up to 32 MB of custom sounds per preset file.");
    }

    internal static void Save(string path, IEnumerable<LootPreset> presets, string root, bool includeSounds)
    {
        var file = new FileInfo(path);
        if (!file.Extension.Equals(".poe2presets", StringComparison.OrdinalIgnoreCase) ||
            file.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            (file.Exists && (file.Attributes & FileAttributes.ReparsePoint) != 0))
            throw new IOException("Choose a regular .poe2presets file.");
        var copies = presets.Take(MaxPresets + 1).Select(Copy).ToList();
        CheckCount(copies.Count);
        LootPreset.Validate(copies);
        var audio = new Dictionary<string, string>();
        int total = 0;
        if (includeSounds)
        {
            foreach (string name in References(copies))
            {
                if (!SoundExists(root, name))
                    throw new IOException("Missing " + name + ". Restore the sound or save without custom sounds.");
                byte[] bytes = LootAlertFiles.ReadRecording(new FileInfo(Path.Combine(root, name)));
                LootAlertFiles.ValidateRecording(name, bytes);
                total += bytes.Length;
                CheckTotal(total);
                audio.Add(name, Convert.ToBase64String(bytes));
            }
        }
        var json = new JavaScriptSerializer { MaxJsonLength = MaxBytes };
        string text = json.Serialize(new { Format = Format, Version = Version, Presets = copies, Sounds = audio });
        if (Utf8.GetByteCount(text) > MaxBytes) throw new IOException("Choose fewer presets or sounds.");
        LootAlertFiles.Publish(file.FullName, Utf8.GetBytes(text), true);
    }

    // Parse inert objects only. Never allow type names in a shared file to
    // control deserialization, including within ignored legacy profile data.
    private sealed class NoTypes : JavaScriptTypeResolver
    {
        public override Type ResolveType(string id) { throw Invalid(); }
        public override string ResolveTypeId(Type type) { return null; }
    }

    private static IOException Invalid()
    {
        return new IOException("Choose a valid .poe2presets file or a loot-editor.json backup with saved presets.");
    }

    private static T Field<T>(Fields fields, string key)
    {
        object value;
        if (fields == null || !fields.TryGetValue(key, out value) || !(value is T)) throw Invalid();
        return (T)value;
    }

    // Require the saved fields explicitly. Deserializing directly to LootStyle
    // would turn missing data into a plausible-looking default preset.
    private static LootPreset ParsePreset(Fields fields, bool legacy)
    {
        var style = Field<Fields>(fields, "Style");
        string id = legacy && !fields.ContainsKey("Id") ? "" : Field<string>(fields, "Id");
        if (!legacy && id == "") throw Invalid();
        return Copy(new LootPreset {
            Id = id, Name = Field<string>(fields, "Name"), Effects = Field<bool>(fields, "Effects"),
            Style = new LootStyle {
                TextColor = Field<string>(style, "TextColor"), BorderColor = Field<string>(style, "BorderColor"),
                BackgroundColor = Field<string>(style, "BackgroundColor"), FontSize = Field<int>(style, "FontSize"),
                Beam = Field<string>(style, "Beam"), Icon = Field<string>(style, "Icon"),
                IconColor = Field<string>(style, "IconColor"), Sound = Field<int>(style, "Sound"),
                Volume = Field<int>(style, "Volume"), CustomSound = Field<string>(style, "CustomSound"),
                Mute = Field<bool>(style, "Mute")
            }
        });
    }

    internal static LootPresetFile Load(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0) throw Invalid();
        try
        {
            string text;
            using (var input = file.OpenRead())
            {
                if (input.Length > MaxBytes) throw new IOException("Choose a preset file under 48 MB.");
                using (var reader = new StreamReader(input, Utf8, false)) text = reader.ReadToEnd().TrimStart('\uFEFF');
            }
            // The larger limit is for base64 strings. Bound JSON structure too
            // so a long array of tiny objects cannot flood the deserializer.
            int tokens = 0;
            foreach (char c in text)
                if ((c == ',' || c == '[' || c == '{') && ++tokens > 1000000) throw Invalid();
            var json = new JavaScriptSerializer(new NoTypes()) { MaxJsonLength = MaxBytes, RecursionLimit = 16 };
            var fields = json.DeserializeObject(text) as Fields;
            if (fields == null) throw Invalid();
            bool legacy = !fields.ContainsKey("Format") && !fields.ContainsKey("Version") &&
                !fields.ContainsKey("Sounds") && fields.ContainsKey("Profiles") && fields["Profiles"] is object[];
            if (!legacy && (Field<string>(fields, "Format") != Format || Field<int>(fields, "Version") != Version))
                throw new IOException("Unsupported preset format or version. Check for overlay updates.");
            var entries = Field<object[]>(fields, "Presets");
            CheckCount(entries.Length);
            var result = new LootPresetFile(entries.Select(e => ParsePreset(e as Fields, legacy)).ToList());
            LootPreset.Validate(result.Presets);
            if (!legacy) result.ReadSounds(Field<Fields>(fields, "Sounds"));
            return result;
        }
        catch (ArgumentException) { throw Invalid(); }
        catch (InvalidOperationException) { throw Invalid(); }
        catch (FormatException) { throw Invalid(); }
        catch (OverflowException) { throw Invalid(); }
    }

    private void ReadSounds(Fields audio)
    {
        var names = new HashSet<string>(References(Presets), StringComparer.OrdinalIgnoreCase);
        int total = 0;
        foreach (string name in audio.Keys)
        {
            if (!names.Remove(name)) throw Invalid();
            string encoded = Field<string>(audio, name);
            if (encoded.Length > ((LootAlertFiles.MaxImportBytes + 2) / 3) * 4)
                throw new IOException("Choose a shorter alert (16 MB or smaller).");
            var bytes = Convert.FromBase64String(encoded);
            total += bytes.Length;
            CheckTotal(total);
            LootAlertFiles.ValidateRecording(name, bytes);
            sounds.Add(name, bytes);
        }
    }

    internal LootPresetFile Select(IEnumerable<LootPreset> selected)
    {
        var items = new HashSet<LootPreset>(selected);
        if (!items.IsSubsetOf(Presets)) throw Invalid();
        var result = new LootPresetFile(Presets.Where(items.Contains).ToList());
        foreach (string name in References(result.Presets))
        {
            byte[] data;
            if (sounds.TryGetValue(name, out data)) result.sounds.Add(name, data);
        }
        return result;
    }

    internal static bool SoundExists(string root, string name)
    {
        if (!LootAlertFiles.ValidName(name) || String.IsNullOrEmpty(root)) return false;
        var folder = new DirectoryInfo(root);
        if (!folder.Exists || (folder.Attributes & FileAttributes.ReparsePoint) != 0) return false;
        var file = new FileInfo(Path.Combine(folder.FullName, name));
        return file.Exists && (file.Attributes & FileAttributes.ReparsePoint) == 0;
    }

    internal int MissingSounds(string root)
    {
        return References(Presets).Count(name => !sounds.ContainsKey(name) && !SoundExists(root, name));
    }

    internal List<LootPreset> InstallSounds(string root, List<string> created)
    {
        var copies = Presets.Select(Copy).ToList();
        var installed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sound in sounds)
            installed.Add(sound.Key, LootAlertFiles.Install(root, sound.Key, sound.Value, created));
        foreach (var preset in copies)
        {
            string name;
            if (installed.TryGetValue(preset.Style.CustomSound, out name)) preset.Style.CustomSound = name;
        }
        return copies;
    }
}
