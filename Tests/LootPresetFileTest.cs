using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

// All files, including the two players' filter folders, live under a fresh
// temporary directory. The recordings only contain synthetic frame headers.
internal static class LootPresetFileTest
{
    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Preset files: " + detail);
    }

    private static void Reject(Action action, string detail)
    {
        try { action(); }
        catch (IOException) { return; }
        throw new InvalidOperationException("Preset files accepted " + detail);
    }

    private static void Transfer(string root)
    {
        string sender = Directory.CreateDirectory(Path.Combine(root, "sender")).FullName;
        string receiver = Directory.CreateDirectory(Path.Combine(root, "receiver")).FullName;
        string backup = Path.Combine(root, "saved.poe2presets");
        var mp3 = new byte[512];
        mp3[0] = 0xff; mp3[1] = 0xfb; mp3[2] = 0x90;
        byte[] wave = {
            82,73,70,70,38,0,0,0,87,65,86,69,102,109,116,32,16,0,0,0,
            1,0,1,0,64,31,0,0,128,62,0,0,2,0,16,0,100,97,116,97,2,0,0,0,0,0 };
        File.WriteAllBytes(Path.Combine(sender, "Ping.mp3"), mp3);
        File.WriteAllBytes(Path.Combine(sender, "Bell.wav"), wave);
        File.WriteAllBytes(Path.Combine(sender, "Private.wav"), wave);

        var book = new LootBook { OutputHash = "private-output", BackupHash = "private-backup" };
        var style = new LootRule { CustomSound = "Ping.mp3", Volume = 123, Mute = true,
            Beam = "Purple", Icon = "Star", IconColor = "Pink", FontSize = 45,
            TextColor = "#123456", BackgroundColor = "#556677", BorderColor = "#AABBCC", MinLevel = 82 };
        book.Profiles[0].Name = "private-profile";
        book.Profiles[0].Rules.Add("Gear:Heavy Belt", style);
        book.Presets.Add(LootPreset.Capture("Belts", style, true));
        book.Presets.Add(LootPreset.Capture("Second ping", style, true));
        book.Presets.Add(LootPreset.Capture("Bell", new LootStyle { CustomSound = "Bell.wav" }, true));
        book.Presets.Add(LootPreset.Capture("Label only", style, false));
        book.Presets.Add(LootPreset.Capture("Alert six", new LootStyle { Sound = 6, Volume = 299 }, true));
        book.Presets.Add(LootPreset.Capture("Unshared", new LootStyle { CustomSound = "Private.wav" }, true));
        var store = new FilterStore(sender, Path.Combine(sender, "loot-editor.json"));
        new LootLibrary(store).Save(book);
        var selected = book.Presets.Take(5).ToArray();
        LootPresetFile.Save(backup, selected, sender, true);
        string text = File.ReadAllText(backup);
        foreach (string secret in new[] { "Profiles", "Rules", "MinLevel", "Heavy Belt", "private-",
            Path.GetFileName(root), "Unshared", "Private.wav" })
            Check(!text.Contains(secret), "export included " + secret);
        var file = LootPresetFile.Load(backup);
        Check(file.Presets.Count == 5 && file.SoundCount == 2 && file.MissingSounds(receiver) == 0 &&
            Directory.GetFiles(receiver).Length == 0, "selection, audio deduplication or read-only preview");
        foreach (var expected in selected)
        {
            var actual = file.Presets.Single(p => p.Id == expected.Id);
            Check(actual.Name == expected.Name && actual.Effects == expected.Effects &&
                expected.Matches(actual.Style), "changed style or identity for " + expected.Name);
        }

        // A preset-only backup can still be used when the original sounds are unavailable.
        File.Delete(Path.Combine(sender, "Ping.mp3"));
        string silent = Path.Combine(root, "references.poe2presets");
        LootPresetFile.Save(silent, selected, sender, false);
        var references = LootPresetFile.Load(silent);
        var created = new List<string>();
        Check(references.SoundCount == 0 && references.MissingSounds(receiver) == 2 &&
            references.MissingSounds(sender) == 1 && references.InstallSounds(receiver, created)
                .Count(p => p.Style.CustomSound == "Ping.mp3") == 2 && created.Count == 0,
            "references-only export lost alerts, counted duplicates or installed audio");
        Reject(() => LootPresetFile.Save(backup, selected, sender, true), "missing audio in a bundled export");
        Check(File.ReadAllText(backup) == text, "failed export replaced a saved backup");

        // A recipient's unrelated Ping.mp3 must survive. Both imported styles
        // should reference the same newly installed copy and reuse Bell.wav.
        byte[] other = (byte[])mp3.Clone();
        other[100] = 23;
        string occupied = Path.Combine(receiver, "Ping.mp3");
        File.WriteAllBytes(occupied, other);
        File.WriteAllBytes(Path.Combine(receiver, "Bell.wav"), wave);
        var installed = file.InstallSounds(receiver, created);
        string renamed = installed.Single(p => p.Name == "Belts").Style.CustomSound;
        Check(renamed != "Ping.mp3" && LootRules.SoundName(renamed) &&
            installed.Count(p => p.Style.CustomSound == renamed) == 2 &&
            installed.Single(p => p.Name == "Bell").Style.CustomSound == "Bell.wav" &&
            created.Single() == Path.Combine(receiver, renamed) &&
            File.ReadAllBytes(created[0]).SequenceEqual(mp3) && File.ReadAllBytes(occupied).SequenceEqual(other),
            "audio collision, reuse or rollback tracking");
        Check(file.Presets.Count(p => p.Style.CustomSound == "Ping.mp3") == 2 &&
            book.Presets[0].Style.CustomSound == "Ping.mp3", "installation edited the source presets");
        created.Clear();
        Check(LootPresetFile.Load(backup).InstallSounds(receiver, created)
            .Count(p => p.Style.CustomSound == renamed) == 2 && created.Count == 0 &&
            Directory.GetFiles(receiver).Length == 3, "repeated load created more copies");

        var legacy = LootPresetFile.Load(store.StatePath);
        Check(legacy.Presets.Count == 6 && legacy.SoundCount == 0 && legacy.MissingSounds(sender) == 1 &&
            legacy.Presets.Single(p => p.Name == "Belts").Id == selected[0].Id, "existing editor backup");
        string savedEditor = File.ReadAllText(store.StatePath);
        Reject(() => LootPresetFile.Save(store.StatePath, selected, sender, false), "export over the editor state");
        Check(File.ReadAllText(store.StatePath) == savedEditor, "invalid destination replaced the editor state");
        LootPresetFile.Save(silent, new[] { selected[3] }, sender, true);
        var single = LootPresetFile.Load(silent);
        Check(!single.Presets.Single().Effects && single.SoundCount == 0 &&
            single.Presets.Single().Style.CustomSound == "", "saving one label-only preset over an older backup");
    }

    private static void Invalid(string root)
    {
        string path = Path.Combine(root, "invalid.poe2presets");
        var json = new JavaScriptSerializer();
        Action<string> reject = content => {
            File.WriteAllText(path, content);
            Reject(() => LootPresetFile.Load(path), "malformed or unsupported preset data");
        };
        reject("Show\n    BaseType == \"Heavy Belt\"");
        reject("{");
        reject("{}");
        var preset = LootPreset.Capture("Custom", new LootStyle { Sound = 4 }, true);
        var other = LootPreset.Capture("Other", new LootStyle(), true);
        string old = json.Serialize(new { Profiles = new[] { new LootProfile() }, Presets = new[] { preset } });
        File.WriteAllText(path, old);
        Check(LootPresetFile.Load(path).Presets.Single().Id.Length == 32, "legacy preset without an ID");
        preset.Id = Guid.NewGuid().ToString("N");
        other.Id = Guid.NewGuid().ToString("N");
        var sounds = new Dictionary<string, string>();
        Func<int, string> payload = version => json.Serialize(new { Format = "Poe2 Overlay loot presets",
            Version = version, Presets = new[] { preset, other }, Sounds = sounds });
        File.WriteAllText(path, payload(1));
        Check(LootPresetFile.Load(path).Presets.Count == 2, "invalid-test control file");
        reject(payload(999));
        reject(payload(1).Replace(other.Id, preset.Id));
        reject(payload(1).Replace(other.Id, "invalid-id"));
        other.Name = "CUSTOM";
        reject(payload(1));
        other.Name = "Other";
        other.Style.Volume = 301;
        reject(payload(1));
        other.Style.Volume = 150;
        foreach (string name in new[] { @"..\outside.wav", "clip.exe", "a;b.mp3" })
        {
            other.Style.CustomSound = name;
            reject(payload(1));
        }
        other.Style.CustomSound = "Ping.mp3";
        sounds["Ping.mp3"] = "invalid base64";
        reject(payload(1));
        sounds["Ping.mp3"] = Convert.ToBase64String(new byte[50]);
        reject(payload(1));
        sounds.Clear();
        sounds[@"..\outside.wav"] = "AA==";
        reject(payload(1));
    }

    internal static void Run()
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),
            "LootPreset-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            Transfer(root);
            Invalid(root);
        }
        finally
        {
            foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) File.Delete(file);
            foreach (string folder in Directory.GetDirectories(root)) Directory.Delete(folder);
            Directory.Delete(root);
        }
        Console.WriteLine("PASS  Preset files, legacy backups, selective sharing, sound collisions and invalid imports.");
    }
}
