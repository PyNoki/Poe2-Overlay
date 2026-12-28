using System;
using System.IO;
using System.Linq;

internal static class LootPresetImportTest
{
    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Preset import: " + detail);
    }

    internal static void Run()
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "PresetMerge-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            string file = Path.Combine(root, "share.poe2presets");
            var store = new FilterStore(root, Path.Combine(root, "editor.json"));
            var library = new LootLibrary(store);
            var book = new LootBook { OutputHash = "own", BackupHash = "backup" };
            var original = LootPreset.Capture(new string('A', LootPreset.NameLimit), new LootStyle { Sound = 3 }, true);
            book = book.WithPreset(null, original);
            var rule = new LootRule { Hidden = true, MinLevel = 82, AlwaysShowTier = 5 };
            original.ApplyTo(rule);
            book.Profiles[0].Rules.Add("Gear:Heavy Belt", rule);
            book.Profiles.Add(new LootProfile { Name = "Other" });
            book.Selected = 1;
            var unique = new LootRule();
            original.ApplyTo(unique);
            book.Profiles[1].Rules.Add("Unique:Heavy Belt", unique);
            book.Profiles[1].Rules.Add("Gold", new LootRule { Sound = 3 });
            library.Save(book);
            var changed = LootPreset.Capture(original.Name.ToLowerInvariant(), new LootStyle { Sound = 8, Beam = "Purple" }, true);
            var separate = LootPreset.Capture("Separate", original.Style, true);
            separate.Id = original.Id;
            LootPresetFile.Save(file, new[] { changed, separate }, root, false);
            var incoming = LootPresetFile.Load(file);
            var result = LootPresetImport.Save(book, incoming, root, false, false, library.Save);
            var saved = library.Load();
            Check(result.Added == 2 && result.Updated == 0 && saved.Presets.Count == 3 &&
                saved.Presets[1].Name.EndsWith(" (2)") && saved.Presets[1].Name.Length == LootPreset.NameLimit &&
                saved.Presets[2].Id != original.Id && saved.Profiles[0].Rules.Values.Single().Sound == 3,
                "keep both with long names and clashing IDs");
            result = LootPresetImport.Save(saved, incoming, root, false, false, library.Save);
            Check(result.Skipped == 2 && result.Book.Presets.Count == 3, "repeating an import is idempotent");
            result = LootPresetImport.Save(saved, incoming, root, true, false, library.Save);
            var restored = library.Load();
            var gear = restored.Profiles[0].Rules.Values.Single();
            Check(result.Updated == 1 && result.Skipped == 1 && gear.Sound == 8 && gear.PresetId == original.Id &&
                gear.Hidden && gear.MinLevel == 82 && gear.AlwaysShowTier == 5 &&
                restored.Profiles[1].Rules["Unique:Heavy Belt"].Beam == "Purple" &&
                restored.Profiles[1].Rules["Gold"].PresetId == "" && restored.Selected == 1 &&
                restored.OutputHash == "own" && restored.BackupHash == "backup" &&
                !File.Exists(store.Output) && rule.Sound == 3 && unique.Sound == 3, "update only linked rules and keep filter ownership");

            string sound = Path.Combine(root, "Ping.mp3");
            var bytes = new byte[512];
            bytes[0] = 0xff; bytes[1] = 0xfb; bytes[2] = 0x90;
            File.WriteAllBytes(sound, bytes);
            var alert = LootPreset.Capture("Ping", new LootStyle { CustomSound = "Ping.mp3" }, true);
            LootPresetFile.Save(file, new[] { alert, separate }, root, true);
            File.Delete(sound);
            incoming = LootPresetFile.Load(file);
            var subset = incoming.Select(incoming.Presets.Skip(1));
            Check(subset.SoundCount == 0 && subset.Presets.Count == 1, "unselected alerts stay out");
            string before = File.ReadAllText(store.StatePath);
            bool failed = false;
            try
            {
                LootPresetImport.Save(restored, incoming, root, false, false, delegate {
                    Check(File.Exists(sound), "install selected sound before saving");
                    throw new IOException("Read only");
                });
            }
            catch (IOException) { failed = true; }
            Check(failed && !File.Exists(sound) && restored.Presets.Count == 3 &&
                File.ReadAllText(store.StatePath) == before, "rollback on a failed save");
            LootPresetFile.Save(file, new[] { alert }, root, false);
            var missing = LootPresetFile.Load(file);
            result = LootPresetImport.Save(restored, missing, root, false, true, library.Save);
            Check(result.Book.Presets.Last().Style.CustomSound == "" && missing.Presets[0].Style.CustomSound == "Ping.mp3",
                "omit an unavailable sound only from the installed copy");
        }
        finally
        {
            foreach (string file in Directory.GetFiles(root)) File.Delete(file);
            Directory.Delete(root);
        }
        Console.WriteLine("PASS  Preset imports, conflicts, linked profiles, audio selection and rollback.");
    }
}
