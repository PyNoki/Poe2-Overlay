using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

// Match by the name shown in the review dialog. A file from another player
// never gets to identify a local rule by supplying an existing preset ID.
internal sealed class LootPresetImport
{
    internal readonly LootBook Book;
    internal int Added, Updated, Skipped;

    private LootPresetImport(LootBook current, List<LootPreset> incoming, bool update)
    {
        var all = new List<LootPreset>(current.Presets);
        var names = all.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        var reserved = new HashSet<string>(incoming.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<string>(all.Select(p => p.Id), StringComparer.OrdinalIgnoreCase);
        foreach (var p in incoming)
        {
            var next = LootPreset.Capture(p.Name, p.Style, p.Effects);
            LootPreset local;
            if (names.TryGetValue(p.Name, out local))
            {
                if (Same(local, next)) { Skipped++; continue; }
                if (update)
                {
                    next.Id = local.Id;
                    next.Name = local.Name;
                    all[all.IndexOf(local)] = next;
                    Updated++;
                    continue;
                }
                // Repeat imports find the previously added copy. Don't take a
                // name belonging to another entry in the incoming file.
                for (int n = 2; ; n++)
                {
                    string suffix = " (" + n.ToString(CultureInfo.InvariantCulture) + ")";
                    int length = Math.Min(p.Name.Length, LootPreset.NameLimit - suffix.Length);
                    if (Char.IsHighSurrogate(p.Name[length - 1])) length--;
                    next.Name = p.Name.Substring(0, length).TrimEnd() + suffix;
                    if (reserved.Contains(next.Name)) continue;
                    if (!names.TryGetValue(next.Name, out local) || Same(local, next)) break;
                }
                if (local != null) { Skipped++; continue; }
            }
            next.Id = ids.Add(p.Id) ? p.Id : Guid.NewGuid().ToString("N");
            names.Add(next.Name, next);
            all.Add(next);
            Added++;
        }
        Book = current.WithPresets(all);
    }

    private static bool Same(LootPreset a, LootPreset b)
    {
        return a.Effects == b.Effects && a.Matches(b.Style);
    }

    internal static LootPresetImport Save(LootBook current, LootPresetFile file, string root,
        bool update, bool omitMissing, Action<LootBook> save)
    {
        var created = new List<string>();
        try
        {
            var incoming = file.InstallSounds(root, created);
            foreach (var preset in incoming)
            {
                string name = preset.Style.CustomSound;
                if (name == "" || LootPresetFile.SoundExists(root, name)) continue;
                if (!omitMissing) throw new IOException("Missing custom alert. Check " + name + " and try again.");
                preset.Style.CustomSound = "";
                preset.Style.Sound = 0;
            }
            var result = new LootPresetImport(current, incoming, update);
            save(result.Book);
            return result;
        }
        catch
        {
            // Only remove files this load created. Reused recordings and
            // similarly named files belonging to another player stay intact.
            foreach (string path in created)
            {
                try { File.Delete(path); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            throw;
        }
    }
}
