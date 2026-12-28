using System;
using System.IO;
using System.Linq;

internal static class LootApplyConflictTest
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("Apply conflicts: " + message);
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (IOException) { return; }
        throw new InvalidOperationException("Unexpected success resolving an Apply conflict.");
    }

    internal static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "Poe2Apply-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var store = new FilterStore(root, Path.Combine(root, "drafts.json"));
            var library = new LootLibrary(store);
            var book = library.Load();
            string output = store.Output, backup = output + ".bak";
            string archive = output + ".saved.bak", second = output + ".saved-2.bak";
            string priorBackup = backup + ".saved.bak";
            string shared = LootRules.Banner + "\nShow\n";
            byte[] external = { 255, 254, 65, 0 };
            File.WriteAllText(output, shared);
            File.WriteAllBytes(backup, external);
            File.WriteAllText(archive, "previous archive");
            book.Profiles[0].Rules["Gold"] = new LootRule { Hidden = true };
            Reject(() => library.Apply(book));
            int prompts = 0;
            Reject(() => library.Apply(book, message => {
                prompts++;
                Check(message.Contains(Path.GetFileName(second)) && message.Contains(Path.GetFileName(priorBackup)),
                    "both new archive names are disclosed");
                return false;
            }));
            Check(prompts == 1 && File.ReadAllText(output) == shared && File.ReadAllBytes(backup).SequenceEqual(external) &&
                !File.Exists(second) && !File.Exists(priorBackup) && !File.Exists(store.StatePath),
                "cancel keeps both files and local ownership unchanged");

            Reject(() => library.Apply(book, message => { File.AppendAllText(backup, "new"); return true; }));
            Check(File.ReadAllText(output) == shared && File.ReadAllBytes(backup).Length == external.Length + 3 &&
                !File.Exists(second) && !File.Exists(priorBackup), "changed backup aborts and restores the filter");
            File.WriteAllBytes(backup, external);
            Reject(() => library.Apply(book, message => { File.WriteAllText(priorBackup, "newer"); return true; }));
            Check(File.ReadAllText(output) == shared && !File.Exists(second) && File.ReadAllText(priorBackup) == "newer" &&
                File.ReadAllBytes(backup).SequenceEqual(external), "archive race cannot overwrite a newer file");
            File.Delete(priorBackup);

            Check(library.Apply(book, message => true) && File.ReadAllText(archive) == "previous archive" &&
                File.ReadAllText(second) == shared && File.ReadAllBytes(priorBackup).SequenceEqual(external) &&
                !File.Exists(backup), "keep both external files without clobbering an older archive");
            var saved = library.Load();
            string first = File.ReadAllText(output);
            Check(saved.OutputHash == FilterStore.Digest(first) && first.Contains("Gold") && !library.Apply(saved),
                "ownership is local and unchanged reapply works");
            saved.Profiles[0].Rules["Gold"].Hidden = false;
            Check(library.Apply(saved) && File.ReadAllText(backup) == first,
                "future changes rotate the local backup normally");

            string current = File.ReadAllText(output);
            File.WriteAllText(backup, "manual backup");
            var staged = library.Load();
            staged.Profiles.Add(new LootProfile { Name = "Shared" });
            staged.Selected = 1;
            using (var locked = new FileStream(output, FileMode.Open, FileAccess.Read, FileShare.Read))
                Reject(() => library.Apply(staged, message => true, saved));
            var restored = library.Load();
            Check(restored.Profiles.Count == 1 && restored.OutputHash == saved.OutputHash &&
                restored.BackupHash == saved.BackupHash && staged.OutputHash == saved.OutputHash &&
                File.ReadAllText(output) == current && File.ReadAllText(backup) == "manual backup" &&
                !File.Exists(backup + ".saved-2.bak"), "failed import and apply restores original profiles and files");
            Check(library.Apply(staged, message => true, saved) && library.Load().Selected == 1 &&
                File.ReadAllText(backup + ".saved-2.bak") == "manual backup" && File.ReadAllText(backup) == current,
                "backup-only conflict keeps external backup and rotates the owned output");
        }
        finally
        {
            foreach (string file in Directory.GetFiles(root)) File.Delete(file);
            Directory.Delete(root);
        }
        Console.WriteLine("PASS  Apply conflict review, preservation, rollback and subsequent edits.");
    }
}
