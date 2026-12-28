using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

internal static class LootBaseSnapshotTest
{
    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Shared base filter: " + detail);
    }

    private static void Reject(Action action, string detail)
    {
        try { action(); }
        catch (IOException) { return; }
        throw new InvalidOperationException("Shared base filter accepted " + detail);
    }

    private static void Files(string root)
    {
        string cache = Directory.CreateDirectory(Path.Combine(root, "OnlineFilters")).FullName;
        string target = Directory.CreateDirectory(Path.Combine(root, "receiver")).FullName;
        var sender = new FilterStore(root, Path.Combine(root, "editor.json"));
        var receiver = new FilterStore(target, Path.Combine(target, "editor.json"));
        var created = new List<string>();
        Check(LootBaseSnapshot.Capture(sender.Sources().Single()) == "" &&
            LootBaseSnapshot.Install(target, "", created) == "standalone" && created.Count == 0,
            "standalone profiles should not install files");
        string original = "# A public filter https://example.org\nShow\n    BaseType == \"Heavy Belt\"\nHide\n";
        string metadata = "#Online Item Filter\n#name:Private name\n#realm:poe2\n#hash:private\n";
        string file = Path.Combine(cache, "subscription");
        File.WriteAllText(file, metadata + original);
        var source = sender.Sources().Single(s => s.Id.StartsWith("online:"));
        Check(LootBaseSnapshot.Capture(source) == original, "online content, attribution or metadata");
        string addon = Path.Combine(root, "Addon.filter");
        string leaf = Path.Combine(root, "Nested.filter");
        File.WriteAllText(leaf, "Show\n    BaseType == \"Gold\"");
        File.WriteAllText(addon, "Import \"Nested.filter\"\nImport \"Absent.filter\" Optional\nHide\n    Class == \"Boots\"");
        string includes = "# C:\\Users\\Private\\Filter\nImport \"Addon.filter\"\n" + original + "Import \"Nested.filter\"\n";
        File.WriteAllText(file, metadata + includes);
        string snapshot = LootBaseSnapshot.Capture(source);
        Check(!snapshot.Contains("Private") && !snapshot.Contains("Import") &&
            snapshot.IndexOf("Gold") < snapshot.IndexOf("Boots") && snapshot.IndexOf("Boots") < snapshot.IndexOf("Heavy Belt") &&
            snapshot.LastIndexOf("Gold") > snapshot.IndexOf("Heavy Belt") && FilterStore.ReadSource(source) == includes,
            "dependency order, repeated and optional imports or preservation of the sender's source");
        string key = LootBaseSnapshot.Install(target, snapshot, created);
        string path = created.Single();
        Check(key.StartsWith("local:") && path != receiver.Output &&
            FilterStore.ReadSource(receiver.Sources().Single(s => s.Id == key)) == snapshot,
            "installed source is not usable without the original subscription");
        created.Clear();
        Check(LootBaseSnapshot.Install(target, snapshot, created) == key && created.Count == 0,
            "same content should reuse the installed file");
        File.WriteAllText(path, "Show\n# my edits");
        string next = LootBaseSnapshot.Install(target, snapshot, created);
        Check(next != key && File.ReadAllText(path) == "Show\n# my edits" &&
            File.ReadAllText(created.Single()) == snapshot, "collision replaced an edited file");
        File.WriteAllText(leaf, "Import \"Addon.filter\"");
        Reject(() => LootBaseSnapshot.Capture(source), "circular dependencies");
        File.WriteAllText(leaf, "Import \"../Outside.filter\" Optional");
        Reject(() => LootBaseSnapshot.Capture(source), "escaping import");
        File.WriteAllText(leaf, "Show\n#" + new string('x', FilterStore.MaxBytes / 2));
        Reject(() => LootBaseSnapshot.Capture(source), "over-budget repeated dependency");
    }

    private static void Sounds()
    {
        const string source = "Show\r\n\tCustomAlertSoundOptional \"Ping.mp3;Bell.wav\" 123 # alert\r\n" +
            "Show\n  CustomAlertSound ping.mp3\nShow\n    CustomAlertSound \"None\"\n# CustomAlertSound ignored.wav";
        Check(new HashSet<string>(LootBaseSnapshot.Sounds(source)).SetEquals(new[] { "Ping.mp3", "Bell.wav" }),
            "custom alert references");
        var installed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "Ping.mp3", "Ping (2).mp3" }, { "Bell.wav", "Bell.wav" } };
        Check(LootBaseSnapshot.Remap(source, installed) ==
            source.Replace("Ping.mp3", "Ping (2).mp3").Replace("ping.mp3", "\"Ping (2).mp3\""),
            "custom alerts should follow an installed sound after a collision");
        installed.Remove("Bell.wav");
        Reject(() => LootBaseSnapshot.Remap(source, installed), "unresolved recording");
        foreach (string invalid in new[] { "Import \"Addon.filter\"", "\timport \"Addon.filter\" Optional",
            "CustomAlertSoundOptional \"C:\\Users\\Player\\a.wav\"", "CustomAlertSound \"../a.mp3\"",
            "CustomAlertSound \"A.mp3;../../Other.wav\"", "CustomAlertSound NUL.wav",
            "CustomAlertSound \"a.mp3\" extra", "CustomAlertSound \"clip.exe\"",
            "\uFEFFImport \"x.filter\"", "Hide\rImport \"x.filter\"", LootRules.Banner })
            Reject(() => LootBaseSnapshot.Validate("Show\n" + invalid), "untrusted directive " + invalid);
    }

    internal static void Run()
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),
            "LootBase-" + Guid.NewGuid().ToString("N"))).FullName;
        try { Files(root); Sounds(); }
        finally
        {
            foreach (string path in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) File.Delete(path);
            foreach (string dir in Directory.GetDirectories(root)) Directory.Delete(dir);
            Directory.Delete(root);
        }
        Console.WriteLine("PASS  Shared base filters, nested imports, alert remapping and file collisions.");
    }
}
