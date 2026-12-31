using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

[Flags]
internal enum LootVariant { Unknown = 0, Plain = 1, Superior = 2, Exceptional = 4, All = 7 }

internal sealed class LootRule : LootStyle
{
    public string PresetId = "";
    public bool QuietBelowLevel = false;
    public bool TierRequiresLevel = false;
    public LootVariant Variants = LootVariant.All;
    public bool ProtectUniques = true;
    public bool Hidden = false, BelowStack = false;
    public int MinStack = 1, MinLevel = 1;
    public int HideBelowTier = 0, AlwaysShowTier = 0;
    // Optional per-rarity choices, in Normal / Magic / Rare order. Older
    // profiles use Rarity and HideBelowTier and need no migration.
    public int[] RarityTiers;
    // Zero follows MinLevel. A fixed override may be higher or lower.
    public int[] RarityLevels;
    public string Rarity = "Any";

    internal const int UseBase = -1, Excluded = 0, AllTiers = 1;
    internal static readonly string[] GearRarities = { "Normal", "Magic", "Rare" };

    internal int LevelFor(int index)
    {
        return RarityLevels == null || RarityLevels[index] == 0 ? MinLevel : RarityLevels[index];
    }

    internal void SetRarityLevel(int index, int value)
    {
        if (RarityLevels == null) RarityLevels = new int[GearRarities.Length];
        RarityLevels[index] = value;
        if (RarityLevels.All(level => level == 0)) RarityLevels = null;
    }

    internal int TierFor(int index)
    {
        if (RarityTiers != null) return RarityTiers[index];
        if (Rarity != "Any" && Rarity != GearRarities[index]) return UseBase;
        return Math.Max(AllTiers, HideBelowTier);
    }

    internal void SetRarityTier(int index, int value)
    {
        if (value <= 0 && !CanExclude(index)) return;
        if (RarityTiers == null)
            RarityTiers = new[] { TierFor(0), TierFor(1), TierFor(2) };
        RarityTiers[index] = value;
        Rarity = "Any";
        HideBelowTier = 0;
    }

    internal bool CanExclude(int index)
    {
        for (int i = 0; i < GearRarities.Length; i++)
            if (i != index && TierFor(i) > 0) return true;
        return false;
    }

    internal int CommonTier()
    {
        if (RarityTiers == null) return Math.Max(AllTiers, HideBelowTier);
        int first = RarityTiers.FirstOrDefault(t => t > 0);
        return RarityTiers.Any(t => t > 0 && t != first) ? 0 : first;
    }

    internal void SetCommonTier(int cutoff)
    {
        if (RarityTiers == null) { HideBelowTier = cutoff; return; }
        for (int i = 0; i < RarityTiers.Length; i++)
            if (RarityTiers[i] > 0) RarityTiers[i] = Math.Max(AllTiers, cutoff);
    }

    internal LootRule Copy()
    {
        var copy = (LootRule)MemberwiseClone();
        if (RarityTiers != null) copy.RarityTiers = (int[])RarityTiers.Clone();
        if (RarityLevels != null) copy.RarityLevels = (int[])RarityLevels.Clone();
        return copy;
    }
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
    public List<LootPreset> Presets = new List<LootPreset>();
    public int Selected = 0;
    public int GearLevelRevision = 0;
    // All profiles share one game file and its previous version.
    public string OutputHash = "", BackupHash = "";

    // Maintain a complete style on every rule for preview, deletion and
    // compatibility with older versions. Saving a preset reuses its ID.
    internal void ResolveLinks(IEnumerable<LootProfile> profiles)
    {
        var byId = Presets.ToDictionary(p => p.Id);
        foreach (var rule in profiles.SelectMany(p => p.Rules.Values))
        {
            if (String.IsNullOrEmpty(rule.PresetId)) continue;
            LootPreset preset;
            if (byId.TryGetValue(rule.PresetId, out preset)) preset.ApplyTo(rule);
            else rule.PresetId = "";
        }
    }

    // Stage global edits separately. A failed save must not change any
    // profile, history entry or pending draft in the open editor.
    internal LootBook WithPreset(LootPreset previous, LootPreset next)
    {
        var presets = new List<LootPreset>(Presets);
        if (previous != null)
        {
            presets.Remove(previous);
            if (next != null) next.Id = previous.Id;
        }
        if (next != null) presets.Add(next);
        return WithPresets(presets);
    }

    internal LootBook WithPresets(List<LootPreset> presets)
    {
        var result = (LootBook)MemberwiseClone();
        result.Presets = presets;
        result.Profiles = Profiles.Select(p => p.Copy()).ToList();
        LootPreset.Validate(result.Presets);
        result.ResolveLinks(result.Profiles);
        return result;
    }
}

internal static class LootRules
{
    internal const string Banner = "# Poe2 Overlay managed PoE2 loot filter";
    internal const string Boundary = "# End of Poe2 Overlay rules";
    internal static readonly string[] Colors = { "Red", "Green", "Blue", "Brown", "White", "Yellow",
        "Cyan", "Grey", "Orange", "Pink", "Purple" };
    internal static readonly string[] Shapes = { "Circle", "Diamond", "Hexagon", "Square", "Star", "Triangle",
        "Cross", "Moon", "Raindrop", "Kite", "Pentagon", "UpsideDownHouse" };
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

    internal static bool ValidStyle(LootStyle style)
    {
        return style != null && style.FontSize >= 1 && style.FontSize <= 45 &&
            style.Sound >= 0 && style.Sound <= 16 && style.Volume >= 0 && style.Volume <= 300 &&
            Hex.IsMatch(style.TextColor ?? "") && Hex.IsMatch(style.BorderColor ?? "") &&
            Hex.IsMatch(style.BackgroundColor ?? "") && (style.Beam == "None" || Colors.Contains(style.Beam)) &&
            Colors.Contains(style.IconColor) && (style.Icon == "None" || Shapes.Contains(style.Icon)) &&
            (style.CustomSound == "" || SoundName(style.CustomSound));
    }

    internal static void Validate(string key, LootRule rule)
    {
        if (!ValidStyle(rule) || String.IsNullOrWhiteSpace(key) || key.Any(Char.IsControl) ||
            (key.StartsWith(FilterEntry.UniquePrefix, StringComparison.OrdinalIgnoreCase) &&
                (rule.MinLevel != 1 || rule.MinStack != 1 || rule.Rarity != "Any")) ||
            rule.Variants == LootVariant.Unknown || (rule.Variants & ~LootVariant.All) != 0 ||
            (rule.TierRequiresLevel && rule.QuietBelowLevel) ||
            ((rule.Variants != LootVariant.All || !rule.ProtectUniques || rule.QuietBelowLevel || rule.TierRequiresLevel) &&
                !key.StartsWith("Gear:", StringComparison.OrdinalIgnoreCase)) ||
            rule.MinLevel < 1 || rule.MinLevel > 100 ||
            rule.MinStack < (rule.BelowStack ? 2 : 1) || rule.MinStack > (key == "Gold" ? 1000000 : 5000) ||
            (rule.HideBelowTier != 0 && (rule.HideBelowTier < 2 || rule.HideBelowTier > 5 ||
                !key.StartsWith("Gear:", StringComparison.OrdinalIgnoreCase))) ||
            (rule.AlwaysShowTier != 0 && (rule.AlwaysShowTier < 2 || rule.AlwaysShowTier > 5 ||
                !key.StartsWith("Gear:", StringComparison.OrdinalIgnoreCase))) ||
            (rule.RarityLevels != null && (rule.RarityLevels.Length != LootRule.GearRarities.Length ||
                !key.StartsWith("Gear:", StringComparison.OrdinalIgnoreCase) ||
                rule.RarityLevels.Any(level => level < 0 || level > 100))) ||
            (rule.RarityTiers != null && (rule.RarityTiers.Length != LootRule.GearRarities.Length ||
                !key.StartsWith("Gear:", StringComparison.OrdinalIgnoreCase) || rule.Rarity != "Any" ||
                rule.HideBelowTier != 0 || rule.RarityTiers.Any(t => t < LootRule.UseBase || t > 5) ||
                !rule.RarityTiers.Any(t => t > 0))) ||
            (rule.Rarity != "Any" && !LootRule.GearRarities.Contains(rule.Rarity)))
            throw new IOException("Check the loot rule for " + key + ".");
    }

    private static string Rgb(string hex)
    {
        int rgb = Int32.Parse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (rgb >> 16) + " " + ((rgb >> 8) & 255) + " " + (rgb & 255) + " 255";
    }

    private static void WriteRule(StringBuilder text, FilterEntry entry, LootRule rule, bool hasUniqueRule = false)
    {
        Validate(entry.Key, rule);
        if (!entry.Stackable && rule.MinStack != 1 ||
            !entry.Gear && (rule.MinLevel != 1 || rule.Rarity != "Any" || rule.HideBelowTier != 0 ||
                rule.AlwaysShowTier != 0 || rule.RarityTiers != null || rule.RarityLevels != null ||
                rule.Variants != LootVariant.All || !rule.ProtectUniques || rule.TierRequiresLevel))
            throw new IOException("The conditions do not apply to " + entry.Name + ".");

        // A separate unique rule owns that rarity until removed. Keep the
        // original protection choice intact for when the player removes it.
        if (!hasUniqueRule && rule.Hidden && !rule.ProtectUniques)
        {
            var unique = rule.Copy();
            unique.Rarity = "Unique";
            int tier = rule.CommonTier();
            unique.HideBelowTier = tier > 1 ? tier : 0;
            WriteRange(text, entry, unique);
        }

        // Test the tier exception before the ordinary exclusions. By default
        // it bypasses the level minimum as it did in older profiles.
        if (rule.AlwaysShowTier != 0)
        {
            var exception = rule.Copy();
            exception.Rarity = "Any";
            exception.RarityTiers = null;
            exception.RarityLevels = null;
            exception.MinLevel = rule.TierRequiresLevel ? rule.MinLevel : 1;
            exception.HideBelowTier = rule.AlwaysShowTier;
            // Keep the tier exception visible below a crafting threshold,
            // without firing the higher-level item's alert or map effects.
            if (rule.QuietBelowLevel)
            {
                var quiet = exception.Copy();
                new LootStyle().CopyTo(quiet, true);
                if (rule.RarityLevels == null)
                {
                    if (rule.MinLevel > 1) WriteBlock(text, entry, quiet, false, "ItemLevel < " + rule.MinLevel);
                }
                else for (int i = 0; i < LootRule.GearRarities.Length; i++)
                {
                    quiet.Rarity = LootRule.GearRarities[i];
                    if (rule.LevelFor(i) > 1) WriteBlock(text, entry, quiet, false, "ItemLevel < " + rule.LevelFor(i));
                }
            }
            if (rule.TierRequiresLevel && rule.RarityLevels != null)
            {
                for (int i = 0; i < LootRule.GearRarities.Length; i++)
                {
                    exception.Rarity = LootRule.GearRarities[i];
                    exception.MinLevel = rule.LevelFor(i);
                    WriteBlock(text, entry, exception, false);
                }
            }
            else WriteBlock(text, entry, exception, false);
        }

        if (rule.RarityTiers == null && rule.RarityLevels == null)
        {
            WriteRange(text, entry, rule);
            return;
        }
        // Emit disjoint exact rarities so a level or tier on Rare can never
        // restrict Normal or Magic. No rule here can include a unique.
        for (int i = 0; i < LootRule.GearRarities.Length; i++)
        {
            int choice = rule.TierFor(i);
            if (choice == LootRule.UseBase || choice == LootRule.Excluded && rule.Hidden) continue;
            var part = rule.Copy();
            part.RarityTiers = null;
            part.RarityLevels = null;
            part.Rarity = LootRule.GearRarities[i];
            part.MinLevel = rule.LevelFor(i);
            if (choice == LootRule.Excluded)
            {
                part.Hidden = true;
                part.MinLevel = 1;
                part.Variants = LootVariant.All;
            }
            part.HideBelowTier = choice > LootRule.AllTiers ? choice : 0;
            WriteRange(text, entry, part);
        }
    }

    // A drop with an extra socket counts as Exceptional even at zero
    // quality. Separate blocks express OR. A single block is an AND.
    private static IEnumerable<string> VariantMatches(FilterEntry entry, LootVariant variants)
    {
        int extra = LootGear.ExceptionalSockets(entry);
        string ordinary = extra == 0 ? "" : Environment.NewLine + "    Sockets < " + extra;
        if (variants == (LootVariant.Plain | LootVariant.Superior))
        {
            yield return "Quality <= 20" + ordinary;
            yield break;
        }
        if ((variants & LootVariant.Plain) != 0)
            yield return "Quality = 0" + ordinary;
        if ((variants & LootVariant.Superior) != 0)
            yield return "Quality >= 1" + Environment.NewLine + "    Quality <= 20" + ordinary;
        if ((variants & LootVariant.Exceptional) != 0)
        {
            yield return "Quality >= 21";
            if (extra > 0) yield return "Sockets >= " + extra;
        }
    }

    private static void Reject(StringBuilder text, FilterEntry entry, LootRule rule, string condition, string variant = null)
    {
        WriteMatch(text, entry, rule, true);
        if (variant != null) text.AppendLine("    " + variant);
        if (condition != null) text.AppendLine("    " + condition);
        text.AppendLine("    DisableDropSound").AppendLine();
    }

    private static void WriteHide(StringBuilder text, FilterEntry entry, LootRule rule, string variant = null)
    {
        // A plain Hide still starts at its selected level. Preserve the
        // separately opted-in unique scope, including its level restriction.
        if (rule.HideBelowTier == 0 || rule.Rarity == "Unique")
        {
            WriteBlock(text, entry, rule, true, variant);
            return;
        }

        // Normal gear has no unidentified tier. Match it directly without
        // relying on how the client reports identification or a missing tier.
        if (rule.Rarity == "Any" || rule.Rarity == "Normal")
        {
            var normal = rule.Copy();
            normal.Rarity = "Normal";
            Reject(text, entry, normal, null, variant);
            if (rule.Rarity == "Normal") return;
        }
        // Failing either minimum is enough. Repeat the variant checks in
        // every block and leave qualifying drops to the base filter.
        if (rule.MinLevel > 1)
            Reject(text, entry, rule, "ItemLevel < " + rule.MinLevel, variant);
        Reject(text, entry, rule, "Identified True", variant);
        Reject(text, entry, rule, "UnidentifiedItemTier <= " + (rule.HideBelowTier - 1), variant);
    }

    private static void WriteRange(StringBuilder text, FilterEntry entry, LootRule rule)
    {
        // Hide targets checked variants. Show rejects unchecked ones first.
        if (rule.Hidden)
        {
            if (rule.Variants == LootVariant.All) WriteHide(text, entry, rule);
            else foreach (string variant in VariantMatches(entry, rule.Variants))
                WriteHide(text, entry, rule, variant);
            return;
        }
        if (rule.Variants != LootVariant.All)
            foreach (string variant in VariantMatches(entry, LootVariant.All ^ rule.Variants))
                Reject(text, entry, rule, variant);
        // A Show minimum must stop lower levels before the base filter can
        // show them. It applies even when a low-level item has a high tier.
        if (entry.Gear && rule.MinLevel > 1)
            Reject(text, entry, rule, "ItemLevel < " + rule.MinLevel);
        WriteBlock(text, entry, rule, false);
        // Require a positive tier match for Show. A drop with no comparable
        // tier can miss both numeric ranges, so stop every remaining item
        // of this base and rarity before the underlying filter can reveal it.
        // Explicit Hide still leaves the upper tiers to the base filter.
        if (rule.HideBelowTier != 0) Reject(text, entry, rule, null);
    }

    private static void WriteMatch(StringBuilder text, FilterEntry entry, LootRule rule, bool hidden)
    {
        // Conditions come solely from the checked catalog. No user-provided
        // key, item name, profile name or file path becomes filter syntax.
        text.AppendLine(hidden ? "Hide" : "Show");
        foreach (string line in entry.Conditions.Split('\n'))
            text.Append("    ").AppendLine(entry.Gear && line == "Rarity <= Rare" && rule.Rarity != "Any"
                ? "Rarity " + rule.Rarity : line);
    }

    private static void WriteBlock(StringBuilder text, FilterEntry entry, LootRule rule, bool hidden, string variant = null)
    {
        WriteMatch(text, entry, rule, hidden);
        if (variant != null) text.AppendLine("    " + variant);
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
            bool hasUniqueRule = false;
            if (entry.SupportsUnique && rules.TryGetValue(entry.UniqueKey, out rule))
            {
                WriteRule(text, entry.UniqueVersion(), rule);
                hasUniqueRule = true;
                matched++;
            }
            if (!rules.TryGetValue(entry.Key, out rule)) continue;
            WriteRule(text, entry, rule, hasUniqueRule);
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
        LootPreset.Validate(book.Presets);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in book.Profiles)
        {
            if (profile == null || String.IsNullOrWhiteSpace(profile.Name) || profile.Name.Any(Char.IsControl) ||
                !names.Add(profile.Name.Trim()) || String.IsNullOrEmpty(profile.Source) || profile.Rules == null)
                throw new IOException("Each loot profile needs a distinct name and a base filter.");
            foreach (var pair in profile.Rules) LootRules.Validate(pair.Key, pair.Value);
        }
        book.ResolveLinks(book.Profiles);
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

    private sealed class ExternalFile
    {
        internal string Original, Archive;
        internal byte[] Contents;

        private static byte[] Read(string path)
        {
            if (!FilterStore.Regular(path))
                throw new IOException(Path.GetFileName(path) + " is not a regular file.");
            return File.ReadAllBytes(path);
        }

        internal void Verify(string path)
        {
            if (!Read(path).SequenceEqual(Contents))
                throw new IOException("A filter changed during confirmation. Review it and apply again.");
        }

        internal static bool Check(List<ExternalFile> conflicts, string path, string expected)
        {
            if (!File.Exists(path)) return false;
            byte[] bytes = Read(path);
            // Compare the original bytes. Even a filter saved with a different
            // encoding can be preserved without parsing or re-encoding it.
            using (var hash = System.Security.Cryptography.SHA256.Create())
                if (Convert.ToBase64String(hash.ComputeHash(bytes)) == expected &&
                    bytes.Take(LootRules.Banner.Length).SequenceEqual(Encoding.UTF8.GetBytes(LootRules.Banner))) return true;
            string archive = path + ".saved.bak";
            for (int n = 2; File.Exists(archive) || Directory.Exists(archive); n++)
                archive = path + ".saved-" + n.ToString(CultureInfo.InvariantCulture) + ".bak";
            conflicts.Add(new ExternalFile { Original = path, Archive = archive, Contents = bytes });
            return true;
        }
    }

    private sealed class ApplyConflict : IOException
    {
        internal readonly List<ExternalFile> Files;

        internal ApplyConflict(List<ExternalFile> files)
            : base(Path.GetFileName(files[0].Original) + " was edited outside the app. Rename it before applying.")
        {
            Files = files;
        }
    }

    internal bool Apply(LootBook book, Func<string, bool> confirm = null, LootBook rollbackBook = null)
    {
        try { return ApplyWithRetry(book, rollbackBook); }
        catch (ApplyConflict conflict)
        {
            if (confirm == null) throw;
            string names = String.Join(Environment.NewLine, conflict.Files.Select(file =>
                Path.GetFileName(file.Original) + "  →  " + Path.GetFileName(file.Archive)));
            if (!confirm("A filter or backup was copied here or edited outside this app.\n\n" +
                "Keep these files under new names in the PoE2 filter folder and apply the selected profile?\n\n" + names +
                "\n\nCancel leaves the files unchanged."))
                throw new IOException("Apply cancelled. The filter and backup are unchanged.");

            // Move only the exact files reviewed. File.Move cannot overwrite
            // another archive, even if one appeared while the prompt was open.
            var moved = new Stack<ExternalFile>();
            try
            {
                foreach (var file in conflict.Files) file.Verify(file.Original);
                foreach (var file in conflict.Files)
                {
                    File.Move(file.Original, file.Archive);
                    moved.Push(file);
                    file.Verify(file.Archive);
                }
                // Re-read the base and verify ownership again. Consent cannot
                // extend to another file introduced during the confirmation.
                return ApplyWithRetry(book, rollbackBook);
            }
            catch (Exception ex)
            {
                var remaining = new List<string>();
                foreach (var file in moved)
                {
                    try { File.Move(file.Archive, file.Original); }
                    catch (IOException) { remaining.Add(Path.GetFileName(file.Archive)); }
                    catch (UnauthorizedAccessException) { remaining.Add(Path.GetFileName(file.Archive)); }
                }
                if (remaining.Count != 0)
                    throw new IOException("Apply failed. Check the saved copies in the filter folder. " +
                        String.Join(", ", remaining), ex);
                throw;
            }
        }
    }

    private bool ApplyWithRetry(LootBook book, LootBook rollbackBook)
    {
        // A reader can briefly hold the filter or backup during rapid edits.
        // Retry only Windows sharing, lock or replace conflicts. Each attempt
        // rechecks ownership after rollback, before writing either file.
        for (int attempt = 0; ; attempt++)
        {
            try { return ApplyOnce(book, rollbackBook); }
            catch (IOException ex)
            {
                int code = ex.HResult & 0xffff;
                if (attempt >= 3 || (code != 32 && code != 33 && code != 1175)) throw;
                System.Threading.Thread.Sleep(35 * (attempt + 1));
            }
        }
    }

    private bool ApplyOnce(LootBook book, LootBook rollbackBook)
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
            if (rule.Hidden && rule.AlwaysShowTier == 0 || rule.CustomSound == "") continue;
            var sound = new FileInfo(Path.Combine(store.Root, rule.CustomSound));
            if (!sound.Exists || (sound.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Put " + rule.CustomSound + " in the PoE2 filter folder or choose another alert.");
        }

        string digest = FilterStore.Digest(text);
        var conflicts = new List<ExternalFile>();
        bool exists = ExternalFile.Check(conflicts, store.Output, book.OutputHash);
        ExternalFile.Check(conflicts, store.Output + ".bak", book.BackupHash);
        if (conflicts.Count != 0) throw new ApplyConflict(conflicts);
        if (exists && digest == book.OutputHash) { Save(book); return false; }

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
            if (exists) FilterStore.Atomic(store.Output, text, true);
            else
            {
                byte[] bytes = new UTF8Encoding(false, true).GetBytes(text);
                if (bytes.Length >= FilterStore.MaxBytes) throw new IOException("The filter is too large.");
                LootAlertFiles.Publish(store.Output, bytes, false);
            }
            return true;
        }
        catch
        {
            book.OutputHash = previous;
            book.BackupHash = backup;
            if (saved) Save(rollbackBook ?? book);
            throw;
        }
    }
}
