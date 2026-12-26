using System;
using System.IO;

internal static class LootSelectionTest
{
    private static void Check(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException("Loot selection: " + reason);
    }

    internal static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "Poe2Selection-" + Guid.NewGuid().ToString("N"));
        string online = Directory.CreateDirectory(Path.Combine(root, "OnlineFilters")).FullName;
        try
        {
            var store = new FilterStore(root, Path.Combine(root, "draft.json"));
            string config = Path.Combine(root, "poe2_production_Config.ini");
            var missing = LootSelection.Read(store);
            Check(!missing.Known && !missing.CanReload && !File.Exists(config), "missing config is read-only");
            Func<string, LootSelection> read = content => {
                File.WriteAllText(config, content);
                var result = LootSelection.Read(store);
                Check(File.ReadAllText(config) == content, "changed game config");
                return result;
            };
            const string active = "item_filter=Poe2 Overlay.filter\n";
            const string loaded = "item_filter_loaded_successfully=";
            var settings = read("[UI]\nitem_filter_sound_volume2=100\n" + loaded + "\"Poe2 Overlay\"\n" +
                " item_filter = \"POE2 OVERLAY.FILTER\" ");
            Check(settings.Known && settings.IsOutputSelected && settings.DisplayName == "Poe2 Overlay" &&
                !settings.LoadFailed && settings.CanReload, "mixed case, quoting, extension and key order");
            Check(read("item_filter=Poe2 Overlay").CanReload, "selection without a last-loaded key");
            foreach (string failure in new[] { "None", "Other.filter", "\"Other\"", "Poe2 Overlay.filter.bak" })
            {
                settings = read(active + loaded + failure);
                Check(settings.Known && settings.IsOutputSelected && settings.LoadFailed && !settings.CanReload,
                    "explicit failure or other filter loaded");
            }

            File.WriteAllText(Path.Combine(root, "Atlas.v2.filter"), "Show\n");
            File.WriteAllText(Path.Combine(online, "cache001"), "#name:Mapping\n#realm:poe2\n#errors:\nShow\n");
            File.WriteAllText(Path.Combine(online, "cache002"), "#name:Broken\n#realm:poe2\n#errors:1\n");
            settings = read("item_filter=Atlas.v2\n" + loaded + "Poe2 Overlay.filter");
            Check(settings.Known && !settings.IsOutputSelected && !settings.CanReload &&
                settings.DisplayName == "Atlas.v2 (local)", "last-loaded filter cannot replace selected local filter");
            settings = read("item_filter=\"cache001\"\n" + loaded + "cache001");
            Check(settings.Known && !settings.LoadFailed && !settings.CanReload &&
                settings.DisplayName == "Mapping (online)", "cached subscription name");
            settings = read("item_filter=cache002\n" + loaded + "None");
            Check(settings.Known && settings.LoadFailed && !settings.CanReload && settings.DisplayName == "cache002",
                "broken subscription falls back to filename");
            Check(!read("item_filter=None").CanReload && !read("item_filter=Poe2 Overlay.filter.bak").CanReload,
                "disabled and similarly named filters");
            foreach (string invalid in new[] { "", "item_filter=", loaded + "Poe2 Overlay", active + "item_filter=Other",
                "item_filter=\"Poe2 Overlay.filter", "item_filter=../Poe2 Overlay.filter", active + loaded,
                active + loaded + "Other\n" + loaded + "Poe2 Overlay", active + loaded + "\"Other",
                "item_filter=Poe2 Overlay\u202e.filter", "item_filter=..\n", "item_filter=Other\0.filter" })
            {
                settings = read(invalid);
                Check(!settings.Known && !settings.IsOutputSelected && !settings.CanReload, "missing or malformed values");
            }
            File.WriteAllBytes(config, new byte[] { 0xFF, 0x80 });
            Check(!LootSelection.Read(store).CanReload && !File.Exists(store.Output) && !File.Exists(store.StatePath),
                "unreadable settings and no side effects");
        }
        finally
        {
            foreach (string file in Directory.GetFiles(online)) File.Delete(file);
            Directory.Delete(online);
            foreach (string file in Directory.GetFiles(root)) File.Delete(file);
            Directory.Delete(root);
        }
        Console.WriteLine("PASS  Local and online filter selection, failed loads and reload safeguards.");
    }
}
