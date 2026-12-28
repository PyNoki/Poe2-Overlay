using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal static class LootPresetBulkTest
{
    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Bulk preset editing: " + detail);
    }

    private static Button Button(Form dialog, string name)
    {
        return dialog.Controls.OfType<Button>().Single(b => b.Text == name);
    }

    // Run the real nested dialogs without waiting for interactive input.
    private static void Browse(LootEditor editor, Action<Form> check)
    {
        bool opened = false;
        Exception failure = null;
        editor.BeginInvoke((Action)delegate {
            var gallery = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Owner == editor);
            if (gallery == null) return;
            try
            {
                gallery.BeginInvoke((Action)delegate {
                    var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Owner == gallery);
                    if (dialog == null) return;
                    opened = true;
                    try { check(dialog); }
                    catch (Exception ex) { failure = ex; }
                    finally { if (dialog.DialogResult == DialogResult.None) dialog.DialogResult = DialogResult.Cancel; }
                });
                Button(gallery, "Edit linked rules…").PerformClick();
            }
            catch (Exception ex) { failure = ex; }
            finally { if (gallery.DialogResult == DialogResult.None) gallery.DialogResult = DialogResult.Cancel; }
        });
        var inspector = editor.Controls.OfType<LootInspector>().Single();
        inspector.Controls[0].Controls.OfType<Button>().Single(b => b.Text == "Browse all…").PerformClick();
        if (failure != null) throw new InvalidOperationException("Bulk preset dialog", failure);
        Check(opened, "gallery access");
    }

    private static void Exercise(FilterStore store)
    {
        var library = new LootLibrary(store);
        var gear = LootPreset.Capture("Equipment", new LootStyle { Sound = 5 }, true);
        var mixed = LootPreset.Capture("Mixed", new LootStyle { Sound = 8 }, true);
        var book = new LootBook().WithPreset(null, gear).WithPreset(null, mixed);
        var rules = book.Profiles[0].Rules;
        gear.ApplyTo(rules["Gear:Storm Dagger"] = new LootRule { MinLevel = 82, AlwaysShowTier = 5,
            RarityLevels = new[] { 0, 83, 0 }, QuietBelowLevel = true });
        mixed.ApplyTo(rules["Gear:Heavy Belt"] = new LootRule { Hidden = true });
        mixed.ApplyTo(rules["Unique:Heavy Belt"] = new LootRule());
        mixed.ApplyTo(rules["Divine Orb"] = new LootRule());
        mixed.ApplyTo(rules["Gear:Assassin Garb"] = new LootRule { MinLevel = 75 });
        rules["Gear:Gelid Staff"] = new LootRule { MinLevel = 74 };
        var other = book.Profiles[0].Copy();
        other.Name = "Other";
        book.Profiles.Add(other);
        library.Save(book);
        using (var editor = new LootEditor(store))
        {
            editor.Open(new Rectangle(-16000, -15000, 1024, 600), true, false);
            var browser = editor.Controls.OfType<LootBrowser>().Single();
            browser.Locate("Storm Dagger");
            Browse(editor, dialog => {
                var list = dialog.Controls.OfType<CheckedListBox>().Single();
                Check(list.CheckedItems.Count == 1 && list.CheckedItems[0].ToString().Contains("Equipment") &&
                    list.CheckedItems[0].ToString().Contains("ilvl 82+") && list.Items[1].ToString().Contains("ilvl 75+"),
                    "preselect the preset of the current item");
                Button(dialog, "Clear").PerformClick();
                Check(!Button(dialog, "Select linked").Enabled && !Button(dialog, "Set ilvl 81").Enabled,
                    "no empty bulk actions");
                list.SetItemChecked(1, true);
                Button(dialog, "Select linked").PerformClick();
            });
            Check(browser.Selection.Length == 4 && browser.Selection.All(item => rules[item.Key].PresetId == mixed.Id) &&
                !Button(editor, "Undo").Enabled, "selection includes hidden, unique and currency without applying a style");
            Browse(editor, dialog => {
                Button(dialog, "Select all").PerformClick();
                Button(dialog, "Cancel").PerformClick();
            });
            Check(!Button(editor, "Undo").Enabled, "cancel leaves profile untouched");
            Browse(editor, dialog => {
                Button(dialog, "Select all").PerformClick();
                var require = dialog.Controls.OfType<CheckBox>().Single();
                Check(!require.Checked, "preserve tier exception modes unless explicitly requested");
                require.Checked = true;
                Button(dialog, "Set ilvl 81").PerformClick();
            });
            Check(editor.SaveDraft(), "save bulk draft");
            var edited = library.Load();
            var current = edited.Profiles[0].Rules;
            var dagger = current["Gear:Storm Dagger"];
            Check(dagger.MinLevel == 81 && dagger.LevelFor(1) == 83 && dagger.TierRequiresLevel && !dagger.QuietBelowLevel &&
                dagger.PresetId == gear.Id && dagger.Sound == 5 && current["Gear:Assassin Garb"].MinLevel == 81 &&
                current["Gear:Heavy Belt"].Hidden && current["Gear:Heavy Belt"].MinLevel == 1 &&
                current["Unique:Heavy Belt"].MinLevel == 1 && current["Divine Orb"].MinLevel == 1 &&
                current["Gear:Gelid Staff"].MinLevel == 74 && edited.Profiles[1].Rules["Gear:Storm Dagger"].MinLevel == 82 &&
                !File.Exists(store.Output), "limit the edit to shown gear in the current profile and preserve links");
            Button(editor, "Undo").PerformClick();
            Check(editor.SaveDraft() && !Button(editor, "Undo").Enabled &&
                library.Load().Profiles[0].Rules["Gear:Assassin Garb"].MinLevel == 75, "one-step undo");
            browser.Locate("Storm Dagger");
            Browse(editor, dialog => {
                dialog.Controls.OfType<CheckBox>().Single().Checked = false;
                var level = dialog.Controls.OfType<NumericUpDown>().Single();
                level.Value = 82;
                Check(!Button(dialog, "Set ilvl 82").Enabled, "no-op edit disabled");
                level.Focus();
                level.Controls.OfType<TextBox>().Single().Text = "80";
                Check(Button(dialog, "Set ilvl 80").Enabled, "a typed minimum enables the button before leaving the field");
                Button(dialog, "Set ilvl 80").PerformClick();
            });
            Check(editor.SaveDraft(), "save custom minimum");
            dagger = library.Load().Profiles[0].Rules["Gear:Storm Dagger"];
            Check(dagger.MinLevel == 80 && !dagger.TierRequiresLevel && dagger.QuietBelowLevel,
                "unchecked option preserves the existing exception mode");
        }
    }

    internal static void Run()
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "LootBulk-" + Guid.NewGuid().ToString("N"))).FullName;
        try { Exercise(new FilterStore(root, Path.Combine(root, "draft.json"))); }
        finally
        {
            foreach (string file in Directory.GetFiles(root)) File.Delete(file);
            Directory.Delete(root);
        }
        Console.WriteLine("PASS  Linked preset selection, level changes, cancellation, profile isolation and undo.");
    }
}
