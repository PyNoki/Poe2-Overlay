using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal static class LootEditorTest
{
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException("Loot editor: " + name);
    }

    private static IEnumerable<Control> Children(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (var nested in Children(child)) yield return nested;
        }
    }

    private static void Exercise(FilterStore store)
    {
        string source = Path.Combine(store.Root, "Original.filter");
        const string original = "Show\n    BaseType == \"Divine Orb\"\n    SetTextColor 100 160 200\n    SetFontSize 12\n    PlayAlertSound 5 90\n\nShow\n";
        File.WriteAllText(source, original);
        File.WriteAllText(Path.Combine(store.Root, "poe2_production_Config.ini"), "item_filter=Original");
        var library = new LootLibrary(store);
        var work = new Rectangle(-16000, -15000, 1280, 720);
        using (var form = new LootEditor(store))
        {
            form.Open(work, false, false);
            var controls = Children(form).ToArray();
            var browser = controls.OfType<LootBrowser>().Single();
            var list = (ListBox)form.Controls.Find("LootItems", true).Single();
            var inspector = controls.OfType<LootInspector>().Single();
            var search = (TextBox)form.Controls.Find("FindLoot", true).Single();
            var reload = (Button)form.Controls.Find("ReloadLoot", true).Single();
            Action<string> click = text => controls.OfType<Button>().Single(b => b.Text == text).PerformClick();
            var sound = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Alert sound");
            Check(form.ClientRectangle.Contains(inspector.Bounds) && !browser.Bounds.IntersectsWith(inspector.Bounds) &&
                work.Contains(form.Bounds), "the list and inspector should fit beside one another");
            Check(!reload.Enabled && !File.Exists(store.StatePath) && !File.Exists(store.Output) &&
                list.Items.Count > 1500 && browser.Selection.Single().Name == "Divine Orb", "opening should be read-only");
            Check(controls.OfType<NumericUpDown>().Single(c => c.AccessibleName == "Label size").Value == 12,
                "display small inherited label sizes accurately");
            sound.SelectedIndex = 11;
            Check(form.SaveDraft() && !File.Exists(store.Output), "editing only saves a draft");
            var profile = library.Load().Profiles[0];
            Check(profile.Rules["Divine Orb"].Sound == 11 && profile.Rules["Divine Orb"].TextColor == "#64A0C8",
                "changing an alert keeps the sampled base color");
            click("Undo");
            Check(form.SaveDraft() && library.Load().Profiles[0].Rules.Count == 0, "undo first override");
            click("Redo");
            search.Text = "orb";
            int divine = list.Items.Cast<FilterEntry>().ToList().FindIndex(e => e.Name == "Divine Orb");
            int chaos = list.Items.Cast<FilterEntry>().ToList().FindIndex(e => e.Name == "Chaos Orb");
            list.ClearSelected();
            list.SetSelected(chaos, true);
            list.SetSelected(divine, true);
            click("Frost");
            Check(form.SaveDraft(), "batch save");
            profile = library.Load().Profiles[0];
            Check(profile.Rules.Count == 2 && profile.Rules["Chaos Orb"].Sound == 0 &&
                profile.Rules["Divine Orb"].Sound == 11 && profile.Rules["Chaos Orb"].Beam == "None" &&
                profile.Rules["Chaos Orb"].TextColor == profile.Rules["Divine Orb"].TextColor, "batch preserves alerts");
            click("My rules");
            Check(list.Items.Count == 2 && search.TextLength == 0, "review all overrides");
            click("Select all");
            click("Hide");
            click("Apply");
            Check(File.ReadAllText(store.Output).EndsWith(original, StringComparison.Ordinal) &&
                library.Load().Profiles[0].Rules.All(pair => pair.Value.Hidden) && !reload.Enabled,
                "apply hides both and leaves game input off outside the game");
            click("Use base");
            Check(list.Items.Count == 0, "use base removes overrides from the filtered list");
            click("Undo");
            Check(list.Items.Count == 2, "undo bulk reset");
            click("Gear");
            search.Text = "Heavy Belt";
            Check(list.Items.Count == 1 && browser.Selection.Single().Gear, "find a base");
            click("Show");
            var rarity = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Gear rarity");
            rarity.SelectedItem = "Rare";
            var level = controls.OfType<NumericUpDown>().Single(c => c.AccessibleName == "Min. item level");
            level.Focus();
            level.Text = "83";
            Check(form.SaveDraft() && library.Load().Profiles[0].Rules["Gear:Heavy Belt"].MinLevel == 83,
                "commit a typed level on save without tabbing out");
            click("Apply");
            Check(File.ReadAllText(store.Output).Contains("Rarity Rare") && File.ReadAllText(source) == original &&
                File.Exists(store.Output + ".bak"), "gear rarity and backup");
            bool command = false;
            form.LeaveEditor += send => command = send;
            form.Open(work, true, true);
            Check(reload.Enabled, "reload after initial publish");
            // This tests the request only. The editor has no access to the game or keyboard.
            reload.PerformClick();
            Check(command, "reload requested");
            command = false;
            File.AppendAllText(store.Output, "# manual change");
            reload.PerformClick();
            Check(!command && File.ReadAllText(store.Output).EndsWith("# manual change"), "failed publish never reloads");
        }
        using (var form = new LootEditor(store))
        {
            form.Open(work, false, false);
            var browser = Children(form).OfType<LootBrowser>().Single();
            browser.Locate("Heavy Belt");
            Check(browser.Selection.Single().Gear && library.Load().Profiles[0].Rules.Count == 3, "restart with draft");
        }
    }

    internal static void Run()
    {
        var items = FilterCatalog.Editor(null);
        Check(LootGear.PastedName("Rarity: Magic\nFine Heavy Belt of Thorns\n--------\nItem Level: 83", items) == "Heavy Belt" &&
            LootGear.PastedName("Rarity: Currency\nDivine Orb\n--------\nStack Size: 2/10", items) == "Divine Orb" &&
            LootGear.PastedName("Rarity: Gem\nUncut Skill Gem\n--------\nLevel: 18", items) == "Uncut Skill Gem (Level 18)" &&
            LootGear.PastedName("ordinary text", items) == null, "manual item lookup");
        string temp = Path.Combine(Path.GetTempPath(), "Poe2LootUi-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try { Exercise(new FilterStore(temp, Path.Combine(temp, "draft.json"))); }
        finally
        {
            foreach (var file in Directory.GetFiles(temp)) File.Delete(file);
            Directory.Delete(temp);
        }
        Console.WriteLine("PASS  Loot editor search, styling, batch edits, undo, draft recovery and manual reload safeguards.");
    }
}
