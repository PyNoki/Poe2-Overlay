using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

// Suggestions only. We look for an example of a named item's style, without
// evaluating the filter, following imports or turning conditions into edits.
internal static class LootSamples
{
    private static readonly Regex Names = new Regex(@"^BaseType[ \t]+==(?:[ \t]+""([^""]{1,100})"")+$");
    private static readonly Regex NonUnique = new Regex(
        @"^Rarity\s+(?:(?:<=|>=|==|=)?\s*(?:Normal|Magic|Rare)(?:\s+(?:Normal|Magic|Rare))*|(?:!=|!|<)\s*Unique)$");
    private static readonly Regex Stack = new Regex(@"^StackSize\s+(>=|<=|==|=|<|>)?\s*([0-9]+)$");
    private static readonly Regex Gem = new Regex(@"^GemLevel\s+(?:==|=)?\s*([0-9]+)$");

    internal static Dictionary<string, LootRule> Read(string sourceText, FilterEntry[] entries)
    {
        var samples = new Dictionary<string, LootRule>(StringComparer.OrdinalIgnoreCase);
        if (String.IsNullOrWhiteSpace(sourceText)) return samples;
        var ranks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var catalog = entries.Where(e => !String.IsNullOrEmpty(e.Conditions) && e.Conditions.StartsWith("BaseType == ", StringComparison.Ordinal))
            .ToDictionary(e => e.Name, StringComparer.OrdinalIgnoreCase);
        using (var reader = new StringReader(sourceText))
        {
            Block block = null;
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                int comment = line.IndexOf('#');
                line = (comment < 0 ? line : line.Substring(0, comment)).TrimStart('\uFEFF').Trim();
                if (line.Length == 0) continue;
                if (line == "Show" || line == "Hide" || line == "Minimal" || line.StartsWith("Import", StringComparison.Ordinal))
                {
                    if (block != null) block.Collect(catalog, samples, ranks);
                    block = line == "Show" ? new Block() : null;
                }
                else if (block != null && !block.ReadLine(line)) block = null;
            }
            if (block != null) block.Collect(catalog, samples, ranks);
        }
        return samples;
    }

    private sealed class Block
    {
        private readonly LootRule style = new LootRule();
        private CaptureCollection names;
        private string gem = "";
        private int rank;
        private bool styled;

        internal void Collect(Dictionary<string, FilterEntry> catalog, Dictionary<string, LootRule> samples,
            Dictionary<string, int> ranks)
        {
            if (!styled || names == null) return;
            foreach (Capture name in names)
            {
                FilterEntry entry;
                int previous;
                if (!catalog.TryGetValue(name.Value + gem, out entry)) continue;
                if (ranks.TryGetValue(entry.Key, out previous) && previous <= rank) continue;
                ranks[entry.Key] = rank;
                samples[entry.Key] = style.Copy();
            }
        }

        internal bool ReadLine(string line)
        {
            if (line.StartsWith("BaseType", StringComparison.Ordinal))
            {
                var match = Names.Match(line);
                if (!match.Success || names != null) return false;
                names = match.Groups[1].Captures;
            }
            else if (line.StartsWith("Rarity", StringComparison.Ordinal)) return NonUnique.IsMatch(line);
            else if (line.StartsWith("GemLevel", StringComparison.Ordinal))
            {
                var match = Gem.Match(line);
                if (!match.Success || gem.Length != 0) return false;
                gem = " (Level " + match.Groups[1].Value + ")";
            }
            else if (line.StartsWith("StackSize", StringComparison.Ordinal))
            {
                var match = Stack.Match(line);
                int count;
                if (!match.Success || !Number(match.Groups[2].Value, 0, 1000000, out count)) return false;
                string op = match.Groups[1].Value;
                if (op == ">") count++;
                if (op == "<" || op == "<=") count = 1;
                // Prefer a rule suitable for a single drop over a large-stack
                // highlight. Among equal candidates keep the first in the file.
                if (count > 1) rank = 1000 + count;
            }
            else if (line == "Continue") return false;
            else if (ReadStyle(line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))) styled = true;
            else rank++;  // Prefer a simpler example with fewer extra conditions.
            return true;
        }

        private bool ReadStyle(string[] fields)
        {
            int n, volume = 50;
            switch (fields[0])
            {
                case "SetTextColor":
                case "SetBorderColor":
                case "SetBackgroundColor":
                    if (fields.Length != 4 && fields.Length != 5) return false;
                    int rgb = 0;
                    for (int i = 1; i < fields.Length; i++)
                    {
                        if (!Number(fields[i], 0, 255, out n)) return false;
                        if (i <= 3) rgb = (rgb << 8) | n;
                    }
                    string color = "#" + rgb.ToString("X6", CultureInfo.InvariantCulture);
                    if (fields[0] == "SetTextColor") style.TextColor = color;
                    else if (fields[0] == "SetBorderColor") style.BorderColor = color;
                    else style.BackgroundColor = color;
                    return true;
                case "SetFontSize":
                    if (fields.Length != 2 || !Number(fields[1], 1, 45, out n)) return false;
                    style.FontSize = n;
                    return true;
                case "PlayEffect":
                    if ((fields.Length != 2 && !(fields.Length == 3 && fields[2] == "Temp")) ||
                        !LootRules.Colors.Contains(fields[1])) return false;
                    style.Beam = fields[1];
                    return true;
                case "MinimapIcon":
                    if (fields.Length != 4 || !Number(fields[1], 0, 2, out n) ||
                        !LootRules.Colors.Contains(fields[2]) || !LootRules.Shapes.Contains(fields[3])) return false;
                    style.IconColor = fields[2];
                    style.Icon = fields[3];
                    return true;
                case "PlayAlertSound":
                    if ((fields.Length != 2 && fields.Length != 3) || !Number(fields[1], 1, 16, out n) ||
                        (fields.Length == 3 && !Number(fields[2], 0, 300, out volume))) return false;
                    style.Sound = n;
                    style.Volume = volume;
                    return true;
                case "DisableDropSound":
                case "EnableDropSound":
                    if (fields.Length != 1) return false;
                    style.Mute = fields[0] == "DisableDropSound";
                    return true;
                default: return false;
            }
        }

        private static bool Number(string text, int minimum, int maximum, out int value)
        {
            return Int32.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) &&
                value >= minimum && value <= maximum;
        }
    }
}
