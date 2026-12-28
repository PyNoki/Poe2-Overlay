using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

// The recipient never resolves an import, subscription ID or path from the
// sender. Capture expands imports on the sender's PC using the normal checks.
internal static class LootBaseSnapshot
{
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    private static readonly Regex PrivateComment = new Regex(
        @"^#(?:Online Item Filter|name:|version:|realm:|errors:|hash:|filterVersion:|filterType:|lastUpdate:|monthTimeStamp:)|[A-Za-z]:\\|(?<![A-Za-z])[A-Za-z]:/|\\\\|/(?:Users|home)/");
    private static readonly Regex CustomSound = new Regex(
        @"\A([ \t]*CustomAlertSound(?:Optional)?[ \t]+)(?:""([^""]+)""|([^"" \t]+))((?:[ \t]+[0-9]{1,3})?[ \t]*)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static string Capture(FilterSource source)
    {
        return Process(FilterStore.ReadSource(source, true), true, null);
    }

    internal static void Validate(string text)
    {
        Process(text, false, null);
    }

    internal static IEnumerable<string> Sounds(string text)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Process(text, false, name => { names.Add(name); return name; });
        return names;
    }

    internal static string Remap(string text, Dictionary<string, string> installed)
    {
        return Process(text, false, name => {
            string replacement;
            if (!installed.TryGetValue(name, out replacement) || !LootAlertFiles.ValidName(replacement))
                throw new IOException("Missing base filter alert. Check " + name + " and try again.");
            return replacement;
        });
    }

    // Use the same parser for validation, collecting recordings and adjusting
    // collisions. Preserve formatting, line endings and public attribution.
    private static string Process(string text, bool capture, Func<string, string> map)
    {
        if (text == "") return text;
        if (text == null || text.Length >= FilterStore.MaxBytes || Utf8.GetByteCount(text) >= FilterStore.MaxBytes ||
            text.Any(c => c == '\uFEFF' || c == '\u2028' || c == '\u2029' ||
                (Char.IsControl(c) && c != '\r' && c != '\n' && c != '\t')))
            throw new IOException("Choose a valid base filter under 8 MB.");
        FilterStore.ValidateSource(text);
        return Regex.Replace(text, @"[^\r\n]+", match => {
            string line = match.Value;
            int hash = line.IndexOf('#');
            string code = hash < 0 ? line : line.Substring(0, hash);
            string directive = code.TrimStart();
            if (directive.StartsWith("Import", StringComparison.OrdinalIgnoreCase) ||
                code.Contains("\\") || code.Contains("../") || code.Contains(":/") || code.Contains("//"))
                throw new IOException("Shared bases cannot contain unresolved imports or external paths.");
            if (capture && hash >= 0 && PrivateComment.IsMatch(line.Substring(hash))) line = code;
            if (!directive.StartsWith("CustomAlertSound", StringComparison.OrdinalIgnoreCase)) return line;

            var sound = CustomSound.Match(code);
            if (!sound.Success) throw new IOException("Check custom alerts in the base filter before sharing.");
            string value = sound.Groups[2].Success ? sound.Groups[2].Value : sound.Groups[3].Value;
            if (value.Equals("none", StringComparison.OrdinalIgnoreCase)) return line;
            string[] names = value.Split(';');
            bool changed = false;
            for (int i = 0; i < names.Length; i++)
            {
                string name = names[i].Trim();
                if (!LootAlertFiles.ValidName(name))
                    throw new IOException("Use MP3 or WAV alerts directly in the PoE2 filter folder.");
                names[i] = map == null ? name : map(name);
                if (names[i] != name) changed = true;
            }
            if (!changed) return line;
            return sound.Groups[1].Value + "\"" + String.Join(";", names) + "\"" +
                sound.Groups[4].Value + line.Substring(code.Length);
        });
    }

    internal static string Install(string root, string text, List<string> created)
    {
        Validate(text);
        if (text == "") return "standalone";
        var folder = new DirectoryInfo(root);
        if (!folder.Exists || (folder.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Open PoE2 once and use a local filter folder to load this profile.");
        byte[] bytes = Utf8.GetBytes(text);
        byte[] digest = Convert.FromBase64String(FilterStore.Digest(text));
        string stem = "Shared base " + BitConverter.ToString(digest, 0, 6).Replace("-", "");
        for (int n = 1; ; n++)
        {
            string name = n == 1 ? stem : stem + " (" + n.ToString(CultureInfo.InvariantCulture) + ")";
            string path = Path.Combine(folder.FullName, name + ".filter");
            var file = new FileInfo(path);
            if (!file.Exists && !Directory.Exists(path))
            {
                LootAlertFiles.Publish(path, bytes, false);
                if (created != null) created.Add(path);
                return "local:" + name;
            }
            if (file.Exists && (file.Attributes & FileAttributes.ReparsePoint) == 0 &&
                file.Length == bytes.Length && File.ReadAllBytes(path).SequenceEqual(bytes)) return "local:" + name;
        }
    }
}
