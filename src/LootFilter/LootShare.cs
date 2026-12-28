using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using Fields = System.Collections.Generic.Dictionary<string, object>;

// The two share formats use the same bounded JSON reader and audio checks.
// Never deserialize incoming data directly into local settings or a LootBook.
internal static class LootShare
{
    private const int MaxAudio = 32 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

    private static void CheckTotal(int total)
    {
        if (total > MaxAudio) throw new IOException("Use up to 32 MB of custom sounds per file.");
    }

    internal static Dictionary<string, string> EncodeSounds(string root, IEnumerable<string> names)
    {
        var audio = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int total = 0;
        foreach (string name in names.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!SoundExists(root, name))
                throw new IOException("Missing " + name + ". Restore the sound or change the alert before exporting.");
            byte[] bytes = LootAlertFiles.ReadRecording(new FileInfo(Path.Combine(root, name)));
            LootAlertFiles.ValidateRecording(name, bytes);
            total += bytes.Length;
            CheckTotal(total);
            audio.Add(name, Convert.ToBase64String(bytes));
        }
        return audio;
    }

    internal static void Write(string path, string extension, int limit, object payload)
    {
        var file = new FileInfo(path);
        if (!file.Extension.Equals(extension, StringComparison.OrdinalIgnoreCase) ||
            file.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            (file.Exists && (file.Attributes & FileAttributes.ReparsePoint) != 0))
            throw new IOException("Choose a regular " + extension + " file.");
        string text = new JavaScriptSerializer { MaxJsonLength = limit }.Serialize(payload);
        if (Utf8.GetByteCount(text) > limit) throw new IOException("The export is too large. Use smaller recordings.");
        LootAlertFiles.Publish(file.FullName, Utf8.GetBytes(text), true);
    }

    // Parse inert objects only. Never allow type names in a shared file to
    // control deserialization, including within ignored legacy profile data.
    private sealed class NoTypes : JavaScriptTypeResolver
    {
        public override Type ResolveType(string id) { throw Invalid(); }
        public override string ResolveTypeId(Type type) { return null; }
    }

    internal static IOException Invalid()
    {
        return new IOException("Invalid or incomplete loot file. Ask for a fresh export.");
    }

    internal static T Field<T>(Fields fields, string key)
    {
        object value;
        if (fields == null || !fields.TryGetValue(key, out value) || !(value is T)) throw Invalid();
        return (T)value;
    }

    internal static LootStyle ParseStyle(Fields style)
    {
        return new LootStyle {
            TextColor = Field<string>(style, "TextColor"), BorderColor = Field<string>(style, "BorderColor"),
            BackgroundColor = Field<string>(style, "BackgroundColor"), FontSize = Field<int>(style, "FontSize"),
            Beam = Field<string>(style, "Beam"), Icon = Field<string>(style, "Icon"),
            IconColor = Field<string>(style, "IconColor"), Sound = Field<int>(style, "Sound"),
            Volume = Field<int>(style, "Volume"), CustomSound = Field<string>(style, "CustomSound"),
            Mute = Field<bool>(style, "Mute")
        };
    }

    internal static T Read<T>(string path, int limit, Func<Fields, T> parse)
    {
        var file = new FileInfo(path);
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0) throw Invalid();
        try
        {
            string text;
            using (var input = file.OpenRead())
            {
                if (input.Length > limit) throw new IOException("This loot file is too large.");
                using (var reader = new StreamReader(input, Utf8, false)) text = reader.ReadToEnd().TrimStart('\uFEFF');
            }
            // The larger limit is for base64 strings. Bound JSON structure too
            // so a long array of tiny objects cannot flood the deserializer.
            int tokens = 0;
            foreach (char c in text)
                if ((c == ',' || c == '[' || c == '{') && ++tokens > 1000000) throw Invalid();
            var json = new JavaScriptSerializer(new NoTypes()) { MaxJsonLength = limit, RecursionLimit = 16 };
            var fields = json.DeserializeObject(text) as Fields;
            if (fields == null) throw Invalid();
            return parse(fields);
        }
        catch (ArgumentException) { throw Invalid(); }
        catch (InvalidOperationException) { throw Invalid(); }
        catch (FormatException) { throw Invalid(); }
        catch (OverflowException) { throw Invalid(); }
    }

    internal static Dictionary<string, byte[]> DecodeSounds(Fields audio, IEnumerable<string> references, bool requireAll)
    {
        var sounds = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(references, StringComparer.OrdinalIgnoreCase);
        int total = 0;
        foreach (string name in audio.Keys)
        {
            if (!names.Remove(name) || !LootAlertFiles.ValidName(name)) throw Invalid();
            string encoded = Field<string>(audio, name);
            if (encoded.Length > ((LootAlertFiles.MaxImportBytes + 2) / 3) * 4)
                throw new IOException("Choose a shorter alert (16 MB or smaller).");
            var bytes = Convert.FromBase64String(encoded);
            total += bytes.Length;
            CheckTotal(total);
            LootAlertFiles.ValidateRecording(name, bytes);
            sounds.Add(name, bytes);
        }
        if (requireAll && names.Count != 0) throw new IOException("A recording is missing. Ask for a fresh profile export.");
        return sounds;
    }

    internal static bool SoundExists(string root, string name)
    {
        if (!LootAlertFiles.ValidName(name) || String.IsNullOrEmpty(root)) return false;
        var folder = new DirectoryInfo(root);
        if (!folder.Exists || (folder.Attributes & FileAttributes.ReparsePoint) != 0) return false;
        var file = new FileInfo(Path.Combine(folder.FullName, name));
        return file.Exists && (file.Attributes & FileAttributes.ReparsePoint) == 0;
    }

    internal static Dictionary<string, string> Install(string root, Dictionary<string, byte[]> sounds, List<string> created)
    {
        var installed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sound in sounds)
            installed.Add(sound.Key, LootAlertFiles.Install(root, sound.Key, sound.Value, created));
        return installed;
    }

    internal static void Rollback(List<string> created)
    {
        // Never remove a reused recording or another player's base filter.
        foreach (string path in created)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
