using System;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Fields = System.Collections.Generic.Dictionary<string, object>;

internal static class LootProfileFileTest
{
    private const string BeltId = "a16d3539cbab4f0e8ea934ac7c5350ab";

    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Profile files: " + detail);
    }

    private static void Reject(Action action, string detail)
    {
        try { action(); }
        catch (IOException) { return; }
        throw new InvalidOperationException("Profile files accepted " + detail);
    }

    private static FilterStore Player(string root, string name)
    {
        string folder = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        return new FilterStore(folder, Path.Combine(folder, "editor.json"));
    }

    private static string Export(string root, string path, byte[] mp3)
    {
        var sender = Player(root, "sender");
        File.WriteAllBytes(Path.Combine(sender.Root, "Ping.mp3"), mp3);
        var ruleSound = (byte[])mp3.Clone();
        ruleSound[100] = 12;
        File.WriteAllBytes(Path.Combine(sender.Root, "Rule only.mp3"), ruleSound);
        // This additional base type exists only in the sender's source.
        File.WriteAllText(Path.Combine(sender.Root, "Original.filter"),
            "Show\n    Class == \"Belts\"\n    BaseType == \"Ember Tracer Belt\"\nHide\n");
        var book = new LootBook { Selected = 1 };
        book.Profiles[0].Name = "private-profile";
        book.Profiles[0].Rules["Waystone (Tier 15)"] = new LootRule { Hidden = true };
        var profile = new LootProfile { Source = "local:Original" };
        book.Profiles.Add(profile);
        var belts = LootPreset.Capture("Belts", new LootStyle { CustomSound = "Ping.mp3", Volume = 177 }, true);
        belts.Id = BeltId;
        var label = LootPreset.Capture("Highlight", new LootStyle { TextColor = "#123456" }, false);
        book.Presets.Add(belts);
        book.Presets.Add(label);
        book.Presets.Add(LootPreset.Capture("Unused", new LootStyle { Sound = 6 }, true));
        LootPreset.Validate(book.Presets);
        profile.Rules["Gear:Heavy Belt"] = new LootRule { Hidden = true };
        profile.Rules["Irradiated Tablet"] = new LootRule { Hidden = true };
        label.ApplyTo(profile.Rules["Unique:Irradiated Tablet"] = new LootRule());
        belts.ApplyTo(profile.Rules["Unique:Heavy Belt"] = new LootRule());
        belts.ApplyTo(profile.Rules["Unique:Ember Tracer Belt"] = new LootRule());
        label.ApplyTo(profile.Rules["Gear:Assassin Garb"] = new LootRule {
            Variants = LootVariant.Exceptional, AlwaysShowTier = 5, TierRequiresLevel = true, MinLevel = 82,
            RarityLevels = new[] { 0, 81, 83 }, RarityTiers = new[] { 1, 0, 4 }, CustomSound = "Rule only.mp3"
        });
        profile.Rules["Gold"] = new LootRule { MinStack = 15000, BelowStack = true, Hidden = true };
        var library = new LootLibrary(sender);
        library.Apply(book);
        book.BackupHash = "private-backup";
        LootProfileFile.Save(path, book, sender);
        string text = File.ReadAllText(path);
        foreach (string secret in new[] { "private-", "Waystone (Tier 15)", "OutputHash", "BackupHash",
            book.OutputHash, Path.GetFileName(root), "local:Original" })
            Check(!text.Contains(secret), "leaked " + secret);
        File.Delete(Path.Combine(sender.Root, "Rule only.mp3"));
        Reject(() => LootProfileFile.Save(path, book, sender), "a missing rule-only recording");
        Check(File.ReadAllText(path) == text, "failed export replaced a backup");
        return File.ReadAllText(sender.Output);
    }

    private static void Transfer(string root, LootProfileFile file, byte[] mp3, string expected)
    {
        var store = Player(root, "receiver");
        var library = new LootLibrary(store);
        var current = library.Load();
        library.Save(current);
        string original = File.ReadAllText(store.StatePath);
        bool staged = false;
        Reject(() => file.Import(current, store, delegate {
            staged = Directory.GetFiles(store.Root, "*.mp3").Length == 2 && Directory.GetFiles(store.Root, "*.filter").Length == 1;
            throw new IOException("Read only");
        }), "failed settings save");
        Check(staged && current.Profiles.Count == 1 && current.Presets.Count == 0 &&
            Directory.GetFiles(store.Root).Single() == store.StatePath && File.ReadAllText(store.StatePath) == original,
            "rollback of new sounds, snapshot and draft");
        var imported = file.Import(current, store, library.Save);
        Check(imported.Selected == 1 && imported.Profiles.Count == 2 && imported.Profiles[1].Name != "Default" &&
            imported.Presets.Count == 3 && !File.Exists(store.Output), "separate draft and all presets before Apply");
        var saved = library.Load();
        Check(saved.Selected == 1 && saved.Profiles[1].Rules.Count == 7 && library.Apply(saved) &&
            File.ReadAllText(store.Output) == expected, "different generated filter after transfer and restart");
        var belts = saved.Presets.Single(p => p.Name == "Belts");
        var changed = saved.WithPreset(belts, LootPreset.Capture(belts.Name, new LootStyle { Sound = 7 }, true));
        Check(changed.Profiles[1].Rules.Values.Count(r => r.Sound == 7) == 2 &&
            library.Apply(changed) && File.ReadAllText(store.Output).Contains("PlayAlertSound 7 "),
            "editing a transferred preset did not update both unique rules");

        // Simulate a recipient with different audio and a clashing preset ID,
        // plus an identical label-only style saved under their own ID.
        store = Player(root, "conflicts");
        library = new LootLibrary(store);
        var other = (byte[])mp3.Clone();
        other[100] = 43;
        string occupied = Path.Combine(store.Root, "Ping.mp3");
        File.WriteAllBytes(occupied, other);
        var local = LootPreset.Capture("Belts", new LootStyle { Sound = 3 }, true);
        local.Id = BeltId;
        var same = LootPreset.Capture("Highlight", new LootStyle { TextColor = "#123456" }, false);
        current = new LootBook().WithPreset(null, local).WithPreset(null, same);
        local.ApplyTo(current.Profiles[0].Rules["Gold"] = new LootRule());
        library.Apply(current);
        string before = File.ReadAllText(store.Output);
        imported = file.Import(current, store, library.Save);
        var rules = imported.Profiles[imported.Selected].Rules;
        var alert = rules["Unique:Heavy Belt"];
        Check(imported.OutputHash == current.OutputHash && File.ReadAllText(store.Output) == before &&
            imported.Profiles[0].Rules["Gold"].Sound == 3 && imported.Presets.Count == 4 &&
            alert.PresetId != local.Id && imported.Presets.Single(p => p.Id == alert.PresetId).Style.CustomSound == alert.CustomSound &&
            alert.CustomSound != "Ping.mp3" && File.ReadAllBytes(Path.Combine(store.Root, alert.CustomSound)).SequenceEqual(mp3) &&
            File.ReadAllBytes(occupied).SequenceEqual(other) && rules["Gear:Assassin Garb"].PresetId == same.Id &&
            rules["Gear:Assassin Garb"].CustomSound == "Rule only.mp3", "name, ID, label-only or recording collision");
        Check(library.Apply(library.Load()) && File.ReadAllText(store.Output).Contains(alert.CustomSound),
            "import failed to preserve local ownership or remap the alert");
    }

    private static void Invalid(string root, string path)
    {
        var json = new JavaScriptSerializer();
        string text = File.ReadAllText(path);
        string invalid = Path.Combine(root, "invalid.poe2profile");
        Action<Action<Fields>> reject = mutate => {
            var fields = (Fields)json.DeserializeObject(text);
            mutate(fields);
            File.WriteAllText(invalid, json.Serialize(fields));
            Reject(() => LootProfileFile.Load(invalid), "invalid file");
        };
        reject(f => f["Version"] = 999);
        reject(f => f["Base"] = "Import \"../external.filter\"\nShow\n");
        reject(f => ((Fields)f["Sounds"]).Clear());
        reject(f => ((Fields)f["Sounds"])["../bad.mp3"] = "AA==");
        reject(f => ((Fields)((Fields)f["Rules"])["Unique:Heavy Belt"])["PresetId"] = Guid.NewGuid().ToString("N"));
        reject(f => ((Fields)((Fields)f["Rules"])["Gold"])["MinStack"] = -1);
        reject(f => ((Fields)((Fields)f["Rules"])["Gold"]).Remove("Hidden"));
    }

    internal static void Run()
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "LootProfile-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            string path = Path.Combine(root, "share.poe2profile");
            var mp3 = new byte[512];
            mp3[0] = 0xff; mp3[1] = 0xfb; mp3[2] = 0x90;
            string expected = Export(root, path, mp3);
            Transfer(root, LootProfileFile.Load(path), mp3, expected);
            Invalid(root, path);
            var store = Player(root, "standalone");
            var library = new LootLibrary(store);
            LootProfileFile.Save(path, new LootBook(), store);
            var empty = LootProfileFile.Load(path).Import(new LootBook(), store, library.Save);
            Check(empty.Profiles[empty.Selected].Source == "standalone" && empty.Presets.Count == 0 &&
                Directory.GetFiles(store.Root, "*.filter").Length == 0, "standalone profile with no presets");
        }
        finally
        {
            foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) File.Delete(file);
            foreach (string folder in Directory.GetDirectories(root)) Directory.Delete(folder);
            Directory.Delete(root);
        }
        Console.WriteLine("PASS  Full profile transfer, editable links, filter parity, conflicts, rollback and malformed files.");
    }
}
