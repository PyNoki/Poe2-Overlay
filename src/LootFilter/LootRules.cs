using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

internal sealed class LootRule
{
    public bool Hidden = false, Mute = false, BelowStack = false;
    public int FontSize = 38, Sound = 0, Volume = 150, MinStack = 1, MinLevel = 1;
    public int HideBelowTier = 0;
    public string TextColor = "#F6F1E4", BorderColor = "#CEAA61", BackgroundColor = "#1F1B28";
    public string Rarity = "Any", Beam = "None", Icon = "None", IconColor = "Yellow", CustomSound = "";

    internal LootRule Copy() { return (LootRule)MemberwiseClone(); }
}

internal sealed class LootProfile
{
    public string Name = "Default", Source = "standalone";
    public Dictionary<string, LootRule> Rules = new Dictionary<string, LootRule>(StringComparer.OrdinalIgnoreCase);

    internal LootProfile Copy()
    {
        var copy = new LootProfile { Name = Name, Source = Source };
        foreach (var pair in Rules) copy.Rules.Add(pair.Key, pair.Value.Copy());
        return copy;
    }
}

internal sealed class LootBook
{
    public List<LootProfile> Profiles = new List<LootProfile> { new LootProfile() };
    public int Selected = 0;
    // All profiles share one game file and its previous version.
    public string OutputHash = "", BackupHash = "";
}

internal static class LootRules
{
    internal const string Banner = "# Poe2 Overlay managed PoE2 loot filter";
    internal const string Boundary = "# End of Poe2 Overlay rules";
    internal static readonly string[] Colors = { "Red", "Green", "Blue", "Brown", "White", "Yellow",
        "Cyan", "Grey", "Orange", "Pink", "Purple" };
    internal static readonly string[] Shapes = { "Circle", "Diamond", "Hexagon", "Square", "Star", "Triangle",
        "Cross", "Moon", "Raindrop", "Kite", "Pentagon", "UpsideDownHouse" };
    private static readonly string[] Rarities = { "Any", "Normal", "Magic", "Rare" };
    private static readonly Regex Hex = new Regex(@"\A#[0-9A-Fa-f]{6}\z");

    internal static bool SoundName(string name)
    {
        // A filter treats semicolons as multiple sounds and # as a comment.
        if (String.IsNullOrWhiteSpace(name) || name.Length > 255 || name != name.Trim() ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Contains(";") || name.Contains("#") ||
            name.Any(Char.IsControl) || String.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(name))) return false;
        return name.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(".wav", StringComparison.OrdinalIgnoreCase);
    }

    internal static void Validate(string key, LootRule rule)
    {
        if (rule == null || String.IsNullOrWhiteSpace(key) || key.Any(Char.IsControl) ||
            rule.FontSize < 1 || rule.FontSize > 45 || rule.Sound < 0 || rule.Sound > 16 ||
            rule.Volume < 0 || rule.Volume > 300 || rule.MinLevel < 1 || rule.MinLevel > 100 ||
            rule.MinStack < (rule.BelowStack ? 2 : 1) || rule.MinStack > (key == "Gold" ? 1000000 : 5000) ||
            (rule.HideBelowTier != 0 && (rule.HideBelowTier < 2 || rule.HideBelowTier > 5 ||
                !key.StartsWith("Gear:", StringComparison.OrdinalIgnoreCase))) ||
            !Rarities.Contains(rule.Rarity) || !Hex.IsMatch(rule.TextColor ?? "") ||
            !Hex.IsMatch(rule.BorderColor ?? "") || !Hex.IsMatch(rule.BackgroundColor ?? "") ||
            (rule.Beam != "None" && !Colors.Contains(rule.Beam)) || !Colors.Contains(rule.IconColor) ||
            (rule.Icon != "None" && !Shapes.Contains(rule.Icon)) ||
            (rule.CustomSound != "" && !SoundName(rule.CustomSound)))
            throw new IOException("Check the loot rule for " + key + ".");
    }

    private static string Rgb(string hex)
    {
        int rgb = Int32.Parse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (rgb >> 16) + " " + ((rgb >> 8) & 255) + " " + (rgb & 255) + " 255";
    }

    private static void WriteRule(StringBuilder text, FilterEntry entry, LootRule rule)
    {
        Validate(entry.Key, rule);
        if (!entry.Stackable && rule.MinStack != 1 ||
            !entry.Gear && (rule.MinLevel != 1 || rule.Rarity != "Any" || rule.HideBelowTier != 0))
            throw new IOException("The conditions do not apply to " + entry.Name + ".");

        // A cutoff always hides the lower tiers. Hide leaves the rest to the
        // base filter, while Show applies the chosen style to the upper tiers.
        if (rule.Hidden || rule.HideBelowTier != 0) WriteBlock(text, entry, rule, true);
        if (!rule.Hidden) WriteBlock(text, entry, rule, false);
    }

    private static void WriteBlock(StringBuilder text, FilterEntry entry, LootRule rule, bool hidden)
    {
        // Conditions come solely from the checked catalog. No user-provided
        // key, item name, profile name or file path becomes filter syntax.
        text.AppendLine(hidden ? "Hide" : "Show");
        foreach (string line in entry.Conditions.Split('\n'))
            text.Append("    ").AppendLine(entry.Gear && line == "Rarity <= Rare" && rule.Rarity != "Any"
                ? "Rarity " + rule.Rarity : line);
        if (rule.MinLevel > 1) text.AppendLine("    ItemLevel >= " + rule.MinLevel);
        if (rule.MinStack > 1) text.AppendLine((rule.BelowStack ? "    StackSize < " : "    StackSize >= ") + rule.MinStack);
        if (rule.HideBelowTier != 0)
            text.AppendLine(hidden ? "    UnidentifiedItemTier <= " + (rule.HideBelowTier - 1) :
                "    UnidentifiedItemTier >= " + rule.HideBelowTier);
        if (hidden || rule.Mute) text.AppendLine("    DisableDropSound");
        if (!hidden)
        {
            text.AppendLine("    SetFontSize " + rule.FontSize);
            text.AppendLine("    SetTextColor " + Rgb(rule.TextColor));
            text.AppendLine("    SetBorderColor " + Rgb(rule.BorderColor));
            text.AppendLine("    SetBackgroundColor " + Rgb(rule.BackgroundColor));
            if (rule.Beam != "None") text.AppendLine("    PlayEffect " + rule.Beam);
            if (rule.Icon != "None") text.AppendLine("    MinimapIcon 1 " + rule.IconColor + " " + rule.Icon);
            if (rule.CustomSound != "")
                text.AppendLine("    CustomAlertSoundOptional \"" + rule.CustomSound + "\" " + rule.Volume);
            else if (rule.Sound != 0) text.AppendLine("    PlayAlertSound " + rule.Sound + " " + rule.Volume);
        }
        text.AppendLine();
    }

    internal static string Generate(FilterEntry[] entries, Dictionary<string, LootRule> rules, string sourceText)
    {
        if (!String.IsNullOrEmpty(sourceText)) FilterStore.ValidateSource(sourceText);
        var text = new StringBuilder();
        text.AppendLine(Banner).AppendLine("# Edit in Poe2 Overlay. External changes stop replacement.").AppendLine();
        int matched = 0;
        foreach (var entry in entries)
        {
            LootRule rule;
            if (!rules.TryGetValue(entry.Key, out rule)) continue;
            WriteRule(text, entry, rule);
            matched++;
        }
        if (matched != rules.Count)
            throw new IOException("Some rules are unavailable with this base. Remove them or switch back to their source.");
        text.AppendLine(Boundary);
        if (String.IsNullOrEmpty(sourceText)) text.AppendLine("Show");
        else text.Append(sourceText);
        return text.ToString();
    }
}

// The editor is completely offline. Saving a draft never touches the game
// directory. Apply re-reads the chosen base, then replaces our own file only.
internal sealed class LootLibrary
{
    private readonly FilterStore store;
    private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = FilterStore.MaxBytes };

    internal LootLibrary(FilterStore store) { this.store = store; }

    private static void Validate(LootBook book)
    {
        if (book == null || book.Profiles == null || book.Selected < 0 || book.Selected >= book.Profiles.Count)
            throw new IOException("Choose a valid loot filter profile.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in book.Profiles)
        {
            if (profile == null || String.IsNullOrWhiteSpace(profile.Name) || profile.Name.Any(Char.IsControl) ||
                !names.Add(profile.Name.Trim()) || String.IsNullOrEmpty(profile.Source) || profile.Rules == null)
                throw new IOException("Each loot profile needs a distinct name and a base filter.");
            foreach (var pair in profile.Rules) LootRules.Validate(pair.Key, pair.Value);
        }
    }

    internal LootBook Load()
    {
        if (!File.Exists(store.StatePath))
        {
            var initial = new LootBook();
            initial.Profiles[0].Source = store.Sources()[0].Id;
            return initial;
        }
        if (!FilterStore.Regular(store.StatePath)) throw new IOException("Cannot read the loot profiles.");
        try
        {
            var book = json.Deserialize<LootBook>(File.ReadAllText(store.StatePath, new UTF8Encoding(false, true)));
            Validate(book);
            foreach (var profile in book.Profiles)
                profile.Rules = new Dictionary<string, LootRule>(profile.Rules, StringComparer.OrdinalIgnoreCase);
            return book;
        }
        catch (ArgumentException ex) { throw new IOException("Invalid loot profiles.", ex); }
        catch (InvalidOperationException ex) { throw new IOException("Invalid loot profiles.", ex); }
    }

    internal void Save(LootBook book)
    {
        Validate(book);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(store.StatePath)));
        FilterStore.Atomic(store.StatePath, json.Serialize(book), false);
    }

    private static void VerifyOwner(string path, string hash)
    {
        if (!FilterStore.Regular(path))
            throw new IOException(Path.GetFileName(path) + " is not a regular file.");
        string text = new UTF8Encoding(false, true).GetString(File.ReadAllBytes(path));
        if (!text.StartsWith(LootRules.Banner, StringComparison.Ordinal) || FilterStore.Digest(text) != hash)
            throw new IOException(Path.GetFileName(path) + " was edited outside the app. Rename it before applying.");
    }

    internal bool Apply(LootBook book)
    {
        Validate(book);
        if (!Directory.Exists(store.Root))
            throw new IOException("Open Path of Exile 2 once to create the filter folder.");
        var profile = book.Profiles[book.Selected];
        var source = store.Sources().FirstOrDefault(s => String.Equals(s.Id, profile.Source, StringComparison.OrdinalIgnoreCase));
        string original = FilterStore.ReadSource(source);
        string text = LootRules.Generate(FilterCatalog.Editor(original), profile.Rules, original);
        foreach (var rule in profile.Rules.Values)
        {
            if (rule.Hidden || rule.CustomSound == "") continue;
            var sound = new FileInfo(Path.Combine(store.Root, rule.CustomSound));
            if (!sound.Exists || (sound.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Put " + rule.CustomSound + " in the PoE2 filter folder or choose another alert.");
        }

        string digest = FilterStore.Digest(text);
        bool exists = File.Exists(store.Output);
        if (exists)
        {
            VerifyOwner(store.Output, book.OutputHash);
            if (digest == book.OutputHash) { Save(book); return false; }
            if (File.Exists(store.Output + ".bak")) VerifyOwner(store.Output + ".bak", book.BackupHash);
        }

        // Commit the ownership record first. A failed settings write must
        // never leave a generated file that the next session can't update.
        string previous = book.OutputHash, backup = book.BackupHash;
        book.OutputHash = digest;
        if (exists) book.BackupHash = previous;
        bool saved = false;
        try
        {
            Save(book);
            saved = true;
            FilterStore.Atomic(store.Output, text, true);
            return true;
        }
        catch
        {
            book.OutputHash = previous;
            book.BackupHash = backup;
            if (saved) Save(book);
            throw;
        }
    }
}
