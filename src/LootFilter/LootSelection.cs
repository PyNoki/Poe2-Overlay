using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

// The editor's base filter and the filter selected by the game are separate.
// Read both game settings from one snapshot. Never change the game's config.
internal sealed class LootSelection
{
    internal string DisplayName { get; private set; }
    internal bool Known { get; private set; }
    internal bool IsOutputSelected { get; private set; }
    internal bool LoadFailed { get; private set; }
    internal bool CanReload { get { return IsOutputSelected && !LoadFailed; } }

    private LootSelection() { DisplayName = "Unknown"; }

    private static bool Same(string a, string b)
    {
        return String.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    // Strip only the recognized extension. A dotted local name or online ID
    // must never turn into an apparent match for the managed file.
    private static string Stem(string file)
    {
        return file.EndsWith(".filter", StringComparison.OrdinalIgnoreCase)
            ? file.Substring(0, file.Length - ".filter".Length) : file;
    }

    private static bool UnsafeChar(char c)
    {
        return Char.IsControl(c) || Char.GetUnicodeCategory(c) == UnicodeCategory.Format ||
            c == '\u2028' || c == '\u2029';
    }

    private static string Name(string raw)
    {
        string value = raw.Trim();
        if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
            value = value.Substring(1, value.Length - 2);
        if (value.Length > 255 || value.Any(UnsafeChar) || value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return null;
        string name = Stem(value);
        return name.Length == 0 || name != name.Trim() || name.EndsWith(".", StringComparison.Ordinal) ? null : name;
    }

    private static string Describe(FilterStore store, string selected)
    {
        if (Same(selected, "None")) return "None";
        var source = store.Sources().FirstOrDefault(s => !String.IsNullOrEmpty(s.Path) &&
            Same(Stem(Path.GetFileName(s.Path)), selected));
        // Unavailable subscriptions may have no usable metadata. Display the
        // safe filename instead, never any part of a path or config line.
        return source == null || String.IsNullOrWhiteSpace(source.Name) || source.Name.Any(UnsafeChar)
            ? selected : source.Name;
    }

    internal static LootSelection Read(FilterStore store)
    {
        var unknown = new LootSelection();
        try
        {
            string config = Path.Combine(store.Root, "poe2_production_Config.ini");
            if (!FilterStore.Regular(config)) return unknown;
            string selected = null, loaded = null;
            foreach (string line in File.ReadLines(config, new UTF8Encoding(false, true)))
            {
                int split = line.IndexOf('=');
                string key = (split < 0 ? line : line.Substring(0, split)).Trim();
                bool active = Same(key, "item_filter");
                if (!active && !Same(key, "item_filter_loaded_successfully")) continue;
                if (split < 0 || (active ? selected : loaded) != null) return unknown;
                string value = Name(line.Substring(split + 1));
                if (value == null) return unknown;
                if (active) selected = value;
                else loaded = value;
            }
            if (selected == null) return unknown;
            string output = Stem(FilterStore.FileName);
            bool ours = Same(selected, output);
            return new LootSelection {
                Known = true,
                DisplayName = ours ? output : Describe(store, selected),
                IsOutputSelected = ours,
                LoadFailed = !Same(selected, "None") && (Same(loaded, "None") ||
                    (ours && loaded != null && !Same(loaded, output)))
            };
        }
        catch (IOException) { return unknown; }
        catch (UnauthorizedAccessException) { return unknown; }
        catch (ArgumentException) { return unknown; }
        catch (System.Security.SecurityException) { return unknown; }
    }
}
