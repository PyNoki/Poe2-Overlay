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
        const string original = "Show\n    BaseType == \"Divine Orb\"\n    SetTextColor 100 160 200\n    SetFontSize 12\n" +
            "    PlayAlertSound 5 90\n    PlayEffect Cyan\n    MinimapIcon 1 Blue Diamond\n\nShow\n";
        File.WriteAllText(source, original);
        string config = Path.Combine(store.Root, "poe2_production_Config.ini");
        const string otherFilter = "item_filter=Original";
        const string ownFilter = "item_filter=Poe2 Overlay.filter\nitem_filter_loaded_successfully=Poe2 Overlay.filter";
        File.WriteAllText(config, otherFilter);
        var library = new LootLibrary(store);
        var work = new Rectangle(-16000, -15000, 1280, 720);
        int conflicts = 0;
        using (var form = new LootEditor(store, message => { conflicts++; return false; }))
        {
            form.Open(work, false, false);
            var controls = Children(form).ToArray();
            var browser = controls.OfType<LootBrowser>().Single();
            var list = (ListBox)form.Controls.Find("LootItems", true).Single();
            var inspector = controls.OfType<LootInspector>().Single();
            var search = (TextBox)form.Controls.Find("FindLoot", true).Single();
            var reload = (Button)form.Controls.Find("ReloadLoot", true).Single();
            var apply = (Button)form.Controls.Find("ApplyLoot", true).Single();
            var destination = (LinkLabel)form.Controls.Find("LootDestination", true).Single();
            var selected = (Label)form.Controls.Find("GameFilter", true).Single();
            var guidance = (Label)form.Controls.Find("LootGuidance", true).Single();
            Action<string> click = text => controls.OfType<Button>().Single(b => b.Text == text).PerformClick();
            var sound = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Alert sound");
            Check(form.ClientRectangle.Contains(inspector.Bounds) && !browser.Bounds.IntersectsWith(inspector.Bounds) &&
                work.Contains(form.Bounds), "the list and inspector should fit beside one another");
            Check(!reload.Enabled && !File.Exists(store.StatePath) && !File.Exists(store.Output) &&
                list.Items.Count > 1500 && browser.Selection.Single().Name == "Divine Orb", "opening should be read-only");
            Check(destination.Text.Contains(FilterStore.FileName) && selected.Text.Contains("Original (local)") &&
                guidance.Text.Contains("Item Filter") && destination.Right <= selected.Left && selected.Right < apply.Left &&
                browser.Bottom <= destination.Top && guidance.Bottom <= form.ClientRectangle.Bottom,
                "distinct output, game selection and setup directions in the footer");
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
            controls.OfType<CheckBox>().Single(c => c.AccessibleName == "Include Normal").Checked = false;
            controls.OfType<CheckBox>().Single(c => c.AccessibleName == "Include Magic").Checked = false;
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
            Check(!reload.Enabled && apply.Enabled && !form.CanReloadSelection() && selected.Text.Contains("Original") &&
                File.ReadAllText(config) == otherFilter, "the source filter is selected in game, not our generated output");
            File.WriteAllText(config, "item_filter=Poe2 Overlay\nitem_filter_loaded_successfully=None");
            click("Refresh");
            Check(!reload.Enabled && apply.Enabled && selected.Text.Contains("Load failed"), "failed load disables reload");
            File.WriteAllText(config, "");
            form.Open(work, true, true);
            Check(!reload.Enabled && apply.Enabled && selected.Text.Contains("Unknown"), "unknown game selection");
            File.WriteAllText(config, ownFilter);
            click("Refresh");
            Check(reload.Enabled && selected.Text.Contains("Poe2 Overlay") && form.CanReloadSelection(),
                "refresh recognizes that the output is selected and loaded");
            File.WriteAllText(config, otherFilter);
            Check(!form.CanReloadSelection(), "a selection change stops the command even before refreshing the UI");
            reload.PerformClick();
            Check(!command && !reload.Enabled && form.Visible && selected.Text.Contains("Original") && apply.Enabled,
                "stale reload click keeps the editor open and sends nothing");
            File.WriteAllText(config, ownFilter);
            form.Open(work, true, true);
            Check(reload.Enabled, "reopening the editor checks the current selection");
            // This tests the request only. The editor has no access to the game or keyboard.
            reload.PerformClick();
            Check(command, "reload requested");
            command = false;
            File.AppendAllText(store.Output, "# manual change");
            reload.PerformClick();
            Check(!command && conflicts == 1 && File.ReadAllText(store.Output).EndsWith("# manual change"),
                "declining to back up an external edit never reloads or replaces it");
        }
        using (var form = new LootEditor(store))
        {
            form.Open(work, false, false);
            var browser = Children(form).OfType<LootBrowser>().Single();
            browser.Locate("Heavy Belt");
            Check(browser.Selection.Single().Gear && library.Load().Profiles[0].Rules.Count == 3, "restart with draft");
        }
    }

    private static void ScreenEdits(FilterStore store)
    {
        File.WriteAllText(Path.Combine(store.Root, "poe2_production_Config.ini"), "item_filter=Original");
        var work = new Rectangle(-16000, -15000, 1280, 720);
        var original = File.ReadAllText(store.Output);
        using (var form = new LootEditor(store))
        {
            form.Open(work, false, false);
            var controls = Children(form).ToArray();
            var browser = controls.OfType<LootBrowser>().Single();
            var list = (ListBox)form.Controls.Find("LootItems", true).Single();
            var pick = (Button)form.Controls.Find("PickLoot", true).Single();
            Action<string> click = name => controls.OfType<Button>().Single(b => b.Text == name).PerformClick();
            bool requested = false;
            form.PickRequested += delegate { requested = true; };
            Check(!pick.Enabled, "a desktop editor must not capture the screen");
            form.Open(work, true, false);
            pick.PerformClick();
            Check(requested, "in-game selection works even when reload is disabled");

            var belt = form.Catalog.Single(e => e.Key == "Gear:Heavy Belt");
            var chaos = form.Catalog.Single(e => e.Key == "Chaos Orb");
            browser.Locate("Divine Orb");
            form.ShowPicked(belt, new[] { chaos, belt, chaos });
            Check(browser.Selection.Single() == belt && list.Items.Count == 2 && !File.Exists(store.StatePath),
                "exact clicked drop selected, prior query cleared, duplicates collapsed, no edit");
            click("All");
            click("On screen");
            Check(list.Items.Count == 2, "last scan stays available in the session");
            form.ShowPicked(belt, new[] { chaos });
            Check(browser.Selection.Single() == belt && list.Items.Count == 2, "a drag selection joins the other hits");
            click("Hide");
            controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Normal tier rule").SelectedItem = "Use base";
            controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Magic tier rule").SelectedItem = "Use base";
            controls.OfType<NumericUpDown>().Single(c => c.AccessibleName == "Min. item level").Value = 82;
            click("Divine");
            Check(form.SaveDraft(), "save Divine appearance");
            var library = new LootLibrary(store);
            var rule = library.Load().Profiles[0].Rules[belt.Key];
            Check(!rule.Hidden && rule.TextColor == "#64A0C8" && rule.Sound == 5 && rule.Volume == 90 &&
                rule.Beam == "Cyan" && rule.Icon == "Diamond" && rule.IconColor == "Blue" && rule.FontSize == 12 &&
                rule.MinLevel == 82 && rule.RarityTiers.SequenceEqual(new[] { -1, -1, 1 }),
                "sampled Divine style includes sound but keeps gear conditions");
            click("Undo");
            Check(browser.Selection.Single().Key == belt.Key && form.SaveDraft() &&
                library.Load().Profiles[0].Rules[belt.Key].Hidden, "undo the whole preset in one step");
            var source = (ComboBox)form.Controls.Find("BaseFilter", true).Single();
            source.SelectedItem = source.Items.Cast<FilterSource>().Single(s => s.Id == "standalone");
            click("Select all");
            click("Divine");
            Check(form.SaveDraft(), "save standalone preset");
            var rules = library.Load().Profiles[0].Rules;
            Check(rules.Count == 2 && rules.Values.All(r => !r.Hidden && r.Sound == 6 && r.Beam == "Red" &&
                r.Icon == "Star" && r.BackgroundColor == "#FFFFFF") && rules[belt.Key].MinLevel == 82 &&
                rules[chaos.Key].Rarity == "Any", "built-in Divine fallback across multiple categories");
            form.ShowPicked(chaos, new[] { chaos });
            Check(list.Items.Count == 1 && browser.Selection.Single().Key == chaos.Key, "new scan replaces the last pile");
            click("Exalted");
            click("Chaos");
            Check(form.SaveDraft() && library.Load().Profiles[0].Rules[chaos.Key].Beam == "Purple",
                "additional currency presets");
        }
        Check(File.ReadAllText(store.Output) == original, "screen picks and presets leave the applied file alone");
    }

    private static void TiersAndPreviews(FilterStore store)
    {
        using (var form = new LootEditor(store))
        {
            form.Open(new Rectangle(-16000, -15000, 1280, 720), true, false);
            var controls = Children(form).ToArray();
            var inspector = controls.OfType<LootInspector>().Single();
            var tier = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Gear tier rule");
            var sound = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Alert sound");
            var volume = controls.OfType<NumericUpDown>().Single(c => c.AccessibleName == "Alert volume");
            var replay = (Button)form.Controls.Find("ReplayAlert", true).Single();
            var previews = new List<LootRule>();
            inspector.PreviewRequested += r => { if (r != null) previews.Add(r); };
            Action<string> click = name => controls.OfType<Button>().Single(b => b.Text == name).PerformClick();
            var trap = form.Catalog.Single(e => e.Key == "Gear:Refined Trap");
            var chaos = form.Catalog.Single(e => e.Key == "Chaos Orb");
            var library = new LootLibrary(store);
            form.ShowPicked(trap, new[] { trap, chaos });
            Check(tier.Visible && tier.SelectedIndex == 0, "default gear tier rule");
            tier.SelectedItem = "Hide below T3";
            Check(form.SaveDraft(), "tier-only rule saved");
            var rule = library.Load().Profiles[0].Rules[trap.Key];
            Check(rule.HideBelowTier == 3 && rule.Hidden && previews.Count == 0,
                "a fresh cutoff keeps higher tiers inherited without playing an alert");
            click("Divine");
            Check(form.SaveDraft() && previews.Count == 1 && previews[0].Sound == 5, "one preview on a preset");
            rule = library.Load().Profiles[0].Rules[trap.Key];
            Check(!rule.Hidden && rule.HideBelowTier == 3, "a preset styles only higher tiers");
            sound.SelectedIndex = 7;
            Check(previews.Count == 2 && previews.Last().Sound == 7 && replay.Enabled, "preview on changing sound");
            volume.Value = 125;
            Check(previews.Count == 3 && previews.Last().Volume == 125, "preview on changing volume");
            replay.PerformClick();
            Check(previews.Count == 4, "manual replay");
            volume.Value = 0;
            Check(!replay.Enabled && previews.Count == 4, "silent volume");
            volume.Value = 120;
            sound.SelectedIndex = 0;
            Check(!replay.Enabled && previews.Count == 5, "no alert leaves the preview silent");
            click("Undo");
            Check(previews.Count == 5 && tier.SelectedIndex == 2, "undo is silent and preserves the cutoff");
            click("Hide");
            Check(form.SaveDraft() && library.Load().Profiles[0].Rules[trap.Key].Hidden && tier.SelectedIndex == 2,
                "return upper tiers to the base filter");
            click("Use base");
            Check(form.SaveDraft() && !library.Load().Profiles[0].Rules.ContainsKey(trap.Key), "reset cutoff");
            form.ShowPicked(chaos, new[] { chaos });
            Check(!tier.Visible && previews.Count == 5, "currency has no gear tier and selecting is silent");
        }
    }

    private static Button ButtonNamed(Form window, string text)
    {
        return Children(window).OfType<Button>().Single(b => b.Text == text || b.AccessibleName == text);
    }

    // Exercise the real modal loop offscreen, including Cancel. Propagate
    // failures after closing the dialog so CI never waits for a click.
    private static void Dialog(Form parent, string action, Action<Form> check)
    {
        Dialog(parent, action, () => ButtonNamed(parent, action).PerformClick(), check);
    }

    private static void Dialog(Form parent, string action, Action open, Action<Form> check)
    {
        Exception failure = null;
        bool opened = false;
        parent.BeginInvoke((Action)delegate {
            var dialog = Application.OpenForms.Cast<Form>().LastOrDefault(f => f.Owner == parent);
            if (dialog == null) return;
            opened = true;
            try { check(dialog); }
            catch (Exception ex) { failure = ex; }
            finally { if (dialog.DialogResult == DialogResult.None) dialog.DialogResult = DialogResult.Cancel; }
        });
        open();
        Check(opened, "open " + action);
        if (failure != null) throw new InvalidOperationException("Preset dialog " + action, failure);
    }

    private static void Gallery(FilterStore store)
    {
        var library = new LootLibrary(store);
        var work = new Rectangle(-16000, -15000, 1280, 800);
        using (var form = new LootEditor(store))
        {
            form.Open(work, false, false);
            var dagger = form.Catalog.Single(e => e.Key == "Gear:Storm Dagger");
            var orb = form.Catalog.Single(e => e.Name == "Chaos Orb");
            form.ShowPicked(dagger, new[] { dagger, orb });
            int previews = 0;
            var inspector = Children(form).OfType<LootInspector>().Single();
            inspector.PreviewRequested += r => { if (r != null) previews++; };
            Dialog(form, "Browse all…", d => {
                Check(!ButtonNamed(d, "Export presets…").Enabled && ButtonNamed(d, "Load presets…").Enabled,
                    "allow loading into an empty library");
                ButtonNamed(d, "Full styles").PerformClick();
            });
            Check(previews == 0 && !File.Exists(store.StatePath), "browsing alone changes nothing");
            Dialog(form, "Browse all…", d => ButtonNamed(d, "Aurora").PerformClick());
            Check(previews == 1 && inspector.CurrentStyle.Sound == 3, "full style previews once");
            Dialog(form, "+ Save preset", d => {
                var name = Children(d).OfType<TextBox>().Single();
                var save = ButtonNamed(d, "Save");
                name.Text = " Divine ";
                Check(!save.Enabled, "reserved preset name");
                name.Text = "  Crafting & maps  ";
                save.PerformClick();
            });
            Check(library.Load().Presets.Single().Name == "Crafting & maps", "save custom preset immediately");
            Dialog(form, "Browse all…", d => Dialog(d, "Export presets…", export => {
                var list = Children(export).OfType<CheckedListBox>().Single();
                Check(list.CheckedItems.Count == 1 && list.Items[0].ToString().Contains("Crafting & maps"),
                    "saved presets checked by default");
                ButtonNamed(export, "Clear").PerformClick();
                Check(!ButtonNamed(export, "Save file…").Enabled, "no empty exports");
                ButtonNamed(export, "Select all").PerformClick();
                Check(ButtonNamed(export, "Save file…").Enabled, "select all custom presets");
                ButtonNamed(export, "Cancel").PerformClick();
            }));
            Dialog(form, "Browse all…", d => {
                ButtonNamed(d, "Colors").PerformClick();
                ButtonNamed(d, "Jade").PerformClick();
            });
            Check(previews == 1 && inspector.CurrentStyle.Sound == 3 && inspector.CurrentStyle.Beam == "Cyan",
                "color-only palette keeps effects without previewing");
            Dialog(form, "+ Save preset", d => {
                var name = Children(d).OfType<TextBox>().Single();
                name.Text = "CRAFTING & MAPS";
                Check(!ButtonNamed(d, "Save").Enabled, "case-insensitive saved name");
                name.Text = "Label";
                Children(d).OfType<CheckBox>().Single(c => c.Visible).Checked = false;
                ButtonNamed(d, "Save").PerformClick();
            });
            Dialog(form, "Browse all…", d => Dialog(d, "Edit Crafting & maps", edit => {
                Children(edit).OfType<TextBox>().Single(t => t.AccessibleName == "Preset name").Text = "Reused";
                ButtonNamed(edit, "Rename").PerformClick();
            }));
            var book = library.Load();
            Check(book.Presets.Single(p => p.Name == "Reused").Style.Icon == "Kite" &&
                !book.Presets.Single(p => p.Name == "Label").Effects, "rename preserves the saved style");
            ButtonNamed(form, "Select all").PerformClick();
            Dialog(form, "Browse all…", d => ButtonNamed(d, "Reused").PerformClick());
            Check(previews == 2 && form.SaveDraft() && library.Load().Profiles[0].Rules.Values.Count(r =>
                r.Sound == 3 && r.Icon == "Kite" && r.PresetId == book.Presets.Single(p => p.Name == "Reused").Id) == 2,
                "saved style links two items with one preview");
            ButtonNamed(form, "Undo").PerformClick();
            Check(form.SaveDraft() && library.Load().Profiles[0].Rules.Count == 1 &&
                library.Load().Presets.Count == 2 && !File.Exists(store.Output), "one undo leaves presets intact");
        }
        using (var form = new LootEditor(store))
        {
            form.Open(work, false, false);
            Dialog(form, "Browse all…", d => ButtonNamed(d, "Label").PerformClick());
            Check(form.SaveDraft() && library.Load().Profiles[0].Rules.Values.Single().Icon == "Kite",
                "saved label-only preset after restart");
        }
    }

    private static void SharedPresets(FilterStore store)
    {
        var library = new LootLibrary(store);
        var book = library.Load();
        var preset = LootPreset.Capture("Shared", new LootStyle { Sound = 3 }, true);
        book = book.WithPreset(null, preset);
        var rule = new LootRule();
        preset.ApplyTo(rule);
        book.Profiles[0].Rules.Add("Divine Orb", rule);
        library.Save(book);
        string path = Path.Combine(store.Root, "bundle.poe2presets");
        LootPresetFile.Save(path, new[] {
            LootPreset.Capture("Shared", new LootStyle { Sound = 9 }, true),
            LootPreset.Capture("Skip", new LootStyle(), false)
        }, store.Root, false);
        var file = LootPresetFile.Load(path);
        using (var form = new LootEditor(store))
        {
            form.Open(new Rectangle(-16000, -15000, 1024, 600), false, false);
            Action review = () => form.ReviewPresets(form, file);
            Dialog(form, "Cancel import", review, dialog => {
                Check(!Children(dialog).OfType<CheckBox>().Single().Checked, "keep existing styles by default");
                ButtonNamed(dialog, "Cancel").PerformClick();
            });
            Check(library.Load().Presets.Single().Style.Sound == 3, "cancel is read only");
            ButtonNamed(form, "Hide").PerformClick();
            Dialog(form, "Load presets", review, dialog => {
                var check = Children(dialog).OfType<CheckBox>().Single();
                Check(check.Enabled, "offer to update matches");
                check.Checked = true;
                Children(dialog).OfType<CheckedListBox>().Single().SetItemChecked(1, false);
                ButtonNamed(dialog, "Load presets").PerformClick();
            });
            book = library.Load();
            Check(book.Presets.Single().Id == preset.Id && book.Profiles[0].Rules["Divine Orb"].Hidden &&
                book.Profiles[0].Rules["Divine Orb"].Sound == 9, "preserve pending item changes and restore selected preset");
            ButtonNamed(form, "Undo").PerformClick();
            Check(form.SaveDraft() && !library.Load().Profiles[0].Rules["Divine Orb"].Hidden &&
                library.Load().Profiles[0].Rules["Divine Orb"].Sound == 9 && !File.Exists(store.Output),
                "undo remains linked after import without applying to the game");
        }
    }

    private static void SharedProfile(FilterStore store)
    {
        var library = new LootLibrary(store);
        string path = Path.Combine(store.Root, "friend.poe2profile");
        var book = new LootBook();
        book.Profiles[0].Rules["Divine Orb"] = new LootRule { Sound = 6 };
        LootProfileFile.Save(path, book, store);
        var file = LootProfileFile.Load(path);
        string config = Path.Combine(store.Root, "poe2_production_Config.ini");
        File.WriteAllText(config, "item_filter=None");
        File.WriteAllText(store.Output, "copied from another player");
        File.WriteAllText(store.Output + ".bak", "old backup");
        int prompts = 0, requests = 0;
        using (var form = new LootEditor(store, message => { prompts++; return false; }))
        {
            form.Open(new Rectangle(-16000, -15000, 1024, 600), true, true);
            form.LeaveEditor += send => { if (send) requests++; };
            Action import = () => form.ReviewAndApplyProfile(file);
            Dialog(form, "Cancel profile import", import, dialog => {
                Check(!Children(dialog).Any(c => c.Text == "Import & reload"), "no reload for a different game filter");
                ButtonNamed(dialog, "Cancel").PerformClick();
            });
            Check(!File.Exists(store.StatePath) && File.ReadAllText(store.Output) == "copied from another player",
                "profile review and cancel must be read only");

            File.WriteAllText(config, "item_filter=Poe2 Overlay.filter\nitem_filter_loaded_successfully=Poe2 Overlay.filter");
            Dialog(form, "Import & reload", import, dialog => ButtonNamed(dialog, "Import & reload").PerformClick());
            var local = library.Load();
            var reload = (Button)form.Controls.Find("ReloadLoot", true).Single();
            var list = (ListBox)form.Controls.Find("LootItems", true).Single();
            Check(prompts == 0 && requests == 1 && reload.Enabled && local.Selected == 1 &&
                local.Profiles[0].Rules.Count == 0 && list.Items.Count == 1 && !ButtonNamed(form, "Undo").Enabled &&
                File.ReadAllText(store.Output + ".saved.bak") == "copied from another player" &&
                File.ReadAllText(store.Output + ".bak.saved.bak") == "old backup" &&
                File.ReadAllText(store.Output).Contains("PlayAlertSound 6 "), "one-click editable import over a foreign output");
            ButtonNamed(form, "Hide").PerformClick();
            reload.PerformClick();
            Check(prompts == 0 && requests == 2 && library.Load().Profiles[1].Rules["Divine Orb"].Hidden,
                "edit and reload after a shared profile without additional file prompts");
            Dialog(form, "Import & apply", import, dialog => ButtonNamed(dialog, "Import & apply").PerformClick());
            local = library.Load();
            Check(prompts == 0 && requests == 2 && local.Selected == 2 && local.Profiles[1].Rules["Divine Orb"].Hidden &&
                !local.Profiles[2].Rules["Divine Orb"].Hidden && !ButtonNamed(form, "Undo").Enabled,
                "repeat import preserves local edits, clears undo and never sends an unsolicited reload");
        }
    }

    private static void LinkedPresets(FilterStore store)
    {
        const string key = "Gear:Storm Dagger";
        var library = new LootLibrary(store);
        var book = library.Load();
        var profile = book.Profiles.Single();
        var preset = LootPreset.Capture("Craft", new LootStyle { Sound = 2, Volume = 110 }, true);
        book = book.WithPreset(null, preset);
        profile = book.Profiles.Single();
        var gear = new LootRule { MinLevel = 82, AlwaysShowTier = 4 };
        preset.ApplyTo(gear);
        profile.Rules.Add(key, gear);
        profile.Rules.Add("Gold", new LootRule { MinStack = 17 });
        preset.ApplyTo(profile.Rules["Gold"]);
        var other = profile.Copy();
        other.Name = "Other";
        other.Rules[key].Hidden = true;
        other.Rules[key].SetRarityLevel(1, 81);
        other.Rules["Gold"].PresetId = "";
        book.Profiles.Add(other);
        library.Save(book);
        using (var form = new LootEditor(store))
        {
            form.Open(new Rectangle(-16000, -15000, 1280, 800), false, false);
            var dagger = form.Catalog.Single(e => e.Key == key);
            form.ShowPicked(dagger, new[] { dagger });
            var controls = Children(form).ToArray();
            var tierLevel = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Tier exception item level");
            Check(tierLevel.Visible && tierLevel.Text == "Any ilvl", "existing tier exceptions default to the current style");
            tierLevel.SelectedItem = "Quiet below";
            ButtonNamed(form, "Hide").PerformClick();
            ButtonNamed(form, "Undo").PerformClick();
            Dialog(form, "Edit Craft", d => {
                Check(ButtonNamed(d, "Import MP3 or WAV").Visible, "import available in the preset editor");
                Children(d).OfType<NumericUpDown>().Single(n => n.AccessibleName == "Label size").Value = 44;
                ButtonNamed(d, "Cancel").PerformClick();
            });
            Check(Children(form).OfType<LootInspector>().Single().CurrentStyle.FontSize == 38, "cancel isolates draft edits");
            Dialog(form, "Edit Craft", d => {
                Children(d).OfType<TextBox>().Single(t => t.AccessibleName == "Preset name").Text = "Crafting";
                Children(d).OfType<NumericUpDown>().Single(n => n.AccessibleName == "Label size").Value = 43;
                Children(d).OfType<ComboBox>().Single(c => c.AccessibleName == "Alert sound").SelectedIndex = 6;
                ButtonNamed(d, "Save changes").PerformClick();
            });
            book = library.Load();
            Check(book.Presets.Single().Name == "Crafting" && book.Presets.Single().Id == preset.Id &&
                book.Profiles.SelectMany(p => p.Rules.Values).Count(r => r.Sound == 6 && r.FontSize == 43) == 3 &&
                book.Profiles[1].Rules["Gold"].Sound == 2 && book.Profiles[1].Rules[key].Hidden &&
                book.Profiles[1].Rules[key].LevelFor(1) == 81 && book.Profiles[0].Rules["Gold"].MinStack == 17 &&
                book.Profiles[0].Rules[key].QuietBelowLevel && !book.Profiles[0].Rules[key].TierRequiresLevel &&
                !File.Exists(store.Output), "rename and edit all links only");
            ButtonNamed(form, "Redo").PerformClick();
            Check(form.SaveDraft() && library.Load().Profiles[0].Rules[key].Hidden &&
                library.Load().Profiles[0].Rules[key].Sound == 6, "redo keeps the new preset");
            ButtonNamed(form, "Undo").PerformClick();
            ButtonNamed(form, "Apply").PerformClick();
            var text = File.ReadAllText(store.Output).Replace("\r", "");
            int quietBlock = text.IndexOf("ItemLevel < 82\n    UnidentifiedItemTier >= 4", StringComparison.Ordinal);
            int end = text.IndexOf("\n\n", Math.Max(0, quietBlock), StringComparison.Ordinal);
            Check(quietBlock >= 0 && end > quietBlock && !text.Substring(quietBlock, end-quietBlock).Contains("PlayAlertSound") &&
                text.Substring(end).Contains("PlayAlertSound 6 110"), "quiet exceptions precede the linked alert");
            form.ShowPicked(dagger, new[] { dagger });
            controls.OfType<NumericUpDown>().Single(n => n.AccessibleName == "Label size").Value = 41;
            Check(form.SaveDraft() && library.Load().Profiles[0].Rules[key].PresetId == "", "local edit unlinks one item");
            ButtonNamed(form, "Undo").PerformClick();
            Check(form.SaveDraft() && library.Load().Profiles[0].Rules[key].PresetId == preset.Id,
                "undo restores the link");
        }
        book = library.Load();
        var unlinked = book.WithPreset(book.Presets.Single(), null);
        Check(unlinked.Profiles.All(p => p.Rules[key].PresetId == "" && p.Rules[key].Sound == 6) &&
            book.Profiles.All(p => p.Rules[key].PresetId == preset.Id), "deletion freezes the last style without mutating the source");
    }

    private static void RarityEdits(FilterStore store)
    {
        var library = new LootLibrary(store);
        var work = new Rectangle(-16000, -15000, 1280, 720);
        using (var form = new LootEditor(store))
        {
            form.Open(work, true, false);
            var controls = Children(form).ToArray();
            var dagger = form.Catalog.Single(e => e.Key == "Gear:Storm Dagger");
            var orb = form.Catalog.Single(e => e.Key == "Chaos Orb");
            form.ShowPicked(dagger, new[] { dagger, orb });
            var level = controls.OfType<NumericUpDown>().Single(c => c.AccessibleName == "Min. item level");
            var common = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Gear tier rule");
            var rare = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Rare tier rule");
            var always = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Always show tier");
            var tierLevel = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Tier exception item level");
            var protect = controls.OfType<CheckBox>().Single(c => c.AccessibleName == "Protect uniques");
            var included = controls.OfType<CheckBox>().Where(c => c.AccessibleName != null &&
                c.AccessibleName.StartsWith("Include ")).ToArray();
            var rareBox = included.Single(c => c.Text == "Rare");
            Action<string> click = name => controls.OfType<Button>().Single(b => b.Text == name).PerformClick();
            level.Value = 82;
            Check(included.Length == 3 && included.All(c => c.Visible && c.Checked) &&
                controls.Any(c => (c.AccessibleName ?? "").Contains("Hide below ilvl 82")), "gear minimum and rarity defaults");
            rareBox.Checked = false;
            Check(rare.Text == "Hide" && included.Count(c => c.Checked) == 2, "Normal and Magic only");
            always.SelectedItem = "T3+";
            Check(tierLevel.Visible && tierLevel.Text == "Any ilvl" && always.Right <= tierLevel.Left &&
                tierLevel.Right <= protect.Left && protect.Visible, "tier exception menus fit beside unique protection");
            click("Apply");
            string generated = File.ReadAllText(store.Output);
            Check(!rareBox.Checked && common.Text == "All tiers" &&
                LootGearMatchTest.First(generated, dagger.Name, "Rare", 80, 3) == "Show" &&
                LootGearMatchTest.First(generated, dagger.Name, "Rare", 82, 2) == "Hide" &&
                LootGearMatchTest.First(generated, dagger.Name, "Normal", 80, 2) == "Hide" &&
                LootGearMatchTest.First(generated, dagger.Name, "Magic", 82, 2) == "Show" &&
                library.Load().Profiles[0].Rules[dagger.Key].AlwaysShowTier == 3,
                "the OR condition independently shows even a low-level, unchecked Rare");
            always.SelectedItem = "Off";
            Check(!tierLevel.Visible, "item level mode only appears for an active tier exception");
            rare.SelectedItem = "T3+";
            Check(rareBox.Checked && common.Text == "Per rarity", "tier exception checks Rare");
            click("Divine");
            click("Apply");
            var rule = library.Load().Profiles[0].Rules[dagger.Key];
            Check(!rule.Hidden && rule.MinLevel == 82 && rule.RarityTiers.SequenceEqual(new[] { 1, 1, 3 }) &&
                LootGearMatchTest.First(File.ReadAllText(store.Output), dagger.Name, "Rare", 82, 2) == "Hide",
                "apply saves each rarity and keeps the shared minimum with a preset");
            common.SelectedItem = "Hide below T4";
            Check(rare.Text == "T4+", "shared cutoff updates included rarities");
            click("Undo");
            Check(rare.Text == "T3+" && common.Text == "Per rarity", "undo restores separate cutoffs");
            var magicMin = controls.OfType<NumericUpDown>().Single(c => c.AccessibleName == "Magic minimum item level");
            var rareMin = controls.OfType<NumericUpDown>().Single(c => c.AccessibleName == "Rare minimum item level");
            var reset = controls.OfType<Button>().Single(c => c.AccessibleName == "Reset Rare minimum item level");
            Check(magicMin.Value == 82 && rareMin.Value == 82 && !reset.Enabled, "levels inherit the default");
            magicMin.Value = 80;
            rareMin.Value = 85;
            level.Value = 83;
            Check(magicMin.Value == 80 && rareMin.Value == 85 && reset.Enabled, "independent minima");
            reset.PerformClick();
            Check(rareMin.Value == 83 && !reset.Enabled, "return one rarity to the default");
            click("Undo");
            Check(rareMin.Value == 85 && reset.Enabled, "undo restores an override");
            always.SelectedItem = "T4+";
            click("Frost");
            click("Apply");
            generated = File.ReadAllText(store.Output);
            Check(LootGearMatchTest.First(generated, dagger.Name, "Magic", 80, 1) == "Show" &&
                LootGearMatchTest.First(generated, dagger.Name, "Normal", 80, 1) == "Hide" &&
                LootGearMatchTest.First(generated, dagger.Name, "Rare", 84, 3) == "Hide" &&
                LootGearMatchTest.First(generated, dagger.Name, "Rare", 80, 4) == "Show",
                "applying a style keeps independent levels, tier requirements and the OR exception");
            tierLevel.SelectedItem = "Quiet below";
            tierLevel.SelectedItem = "Min ilvl";
            click("Apply");
            generated = File.ReadAllText(store.Output);
            rule = library.Load().Profiles[0].Rules[dagger.Key];
            Check(rule.TierRequiresLevel && !rule.QuietBelowLevel &&
                LootGearMatchTest.First(generated, dagger.Name, "Rare", 84, 4) == "Hide" &&
                LootGearMatchTest.First(generated, dagger.Name, "Rare", 85, 4) == "Show" &&
                LootGearMatchTest.First(generated, dagger.Name, "Magic", 80, 4) == "Show" &&
                controls.Any(c => (c.AccessibleName ?? "").Contains("T4+ at rarity min")),
                "requiring the minimum replaces quiet mode and checks each rarity's level");
            form.ShowPicked(orb, new[] { orb });
            Check(!rare.Visible && !rareMin.Visible && !reset.Visible && !always.Visible && !tierLevel.Visible &&
                included.All(c => !c.Visible), "unrelated items have no rarity options");
        }
        using (var form = new LootEditor(store))
        {
            form.Open(work, true, false);
            var controls = Children(form).ToArray();
            Check(controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Rare tier rule").Text == "T3+" &&
                controls.OfType<NumericUpDown>().Single(c => c.AccessibleName == "Rare minimum item level").Value == 85 &&
                controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Always show tier").Text == "T4+" &&
                controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Tier exception item level").Text == "Min ilvl" &&
                controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Magic tier rule").Text == "All tiers",
                "per-rarity controls survive restart");
        }
    }

    private static void VariantEdits(FilterStore store)
    {
        var work = new Rectangle(-16000, -15000, 1280, 800);
        var library = new LootLibrary(store);
        using (var form = new LootEditor(store))
        {
            form.Open(work, true, false);
            var controls = Children(form).ToArray();
            var browser = controls.OfType<LootBrowser>().Single();
            var resolve = LootLabelMatch.Resolver(form.Catalog, true);
            var plain = resolve("Knight Armour");
            var superior = resolve("Superior Knight Armour");
            var exceptional = resolve("Exceptional Knight Armour");
            var orb = resolve("Chaos Orb");
            var variants = controls.OfType<CheckBox>().Where(c =>
                (c.AccessibleName ?? "").EndsWith(" variant")).ToArray();
            var list = (ListBox)form.Controls.Find("LootItems", true).Single();
            form.ShowPicked(superior, new[] { exceptional, superior, plain, orb });
            Check(list.Items.Count == 2 && browser.Selection.Single().DropName == "Superior Knight Armour" &&
                variants.Length == 3 && variants.All(c => c.Visible && c.Checked) && !File.Exists(store.StatePath),
                "one row per base with clicked prefix and no automatic changes");
            variants.Single(c => c.Text == "Plain").Checked = false;
            ButtonNamed(form, "Frost").PerformClick();
            ButtonNamed(form, "Apply").PerformClick();
            string text = File.ReadAllText(store.Output);
            var rule = library.Load().Profiles[0].Rules.Single();
            Check(rule.Key == plain.Key && rule.Value.Variants == (LootVariant.Superior | LootVariant.Exceptional) &&
                !text.Contains("Superior Knight Armour") && !text.Contains("Exceptional Knight Armour") &&
                LootGearMatchTest.First(text, plain.Name, "Normal", 80, 1, 0, 2) == "Hide" &&
                LootGearMatchTest.First(text, plain.Name, "Magic", 80, 1, 1, 2) == "Show" &&
                LootGearMatchTest.First(text, plain.Name, "Rare", 80, 1, 0, 3) == "Show",
                "one style for Superior and Exceptional, with the exact base in the game file");
            form.ShowPicked(exceptional, new[] { plain, superior, exceptional });
            Check(browser.Selection.Single().DropName == "Exceptional Knight Armour" &&
                !variants.Single(c => c.Text == "Plain").Checked, "picking another variant reopens the same rule");
            variants.Single(c => c.Text == "Superior").Checked = false;
            ButtonNamed(form, "Undo").PerformClick();
            Check(variants.Single(c => c.Text == "Superior").Checked &&
                browser.Selection.Single().DropName == "Exceptional Knight Armour", "undo keeps the scanned prefix");
            ButtonNamed(form, "Gear").PerformClick();
            browser.Locate(plain.Name);
            Check(browser.Selection.Single().Variant == LootVariant.Unknown, "scan annotations stay out of the catalog");
            form.ShowPicked(orb, new[] { orb, plain });
            Check(variants.All(c => !c.Visible), "no variant controls for currency");
            var protect = controls.OfType<CheckBox>().Single(c => c.AccessibleName == "Protect uniques");
            Check(!protect.Visible, "unique toggle is gear only");
            var focus = resolve("Sacred Focus");
            form.ShowPicked(focus, new[] { focus });
            ButtonNamed(form, "Hide").PerformClick();
            ButtonNamed(form, "Apply").PerformClick();
            Check(protect.Visible && protect.Checked &&
                LootGearMatchTest.First(File.ReadAllText(store.Output), focus.Name, "Unique", 82, 0) == "Base",
                "hiding a new base protects uniques");
            protect.Checked = false;
            ButtonNamed(form, "Apply").PerformClick();
            Check(LootGearMatchTest.First(File.ReadAllText(store.Output), focus.Name, "Unique", 82, 0) == "Hide" &&
                library.Load().Profiles[0].Rules[plain.Key].ProtectUniques, "unique opt-out is specific to Sacred Focus");
            form.ShowPicked(focus, new[] { focus, plain });
            ButtonNamed(form, "Select all").PerformClick();
            Check(protect.CheckState == CheckState.Indeterminate, "show mixed protection across gear");
            ButtonNamed(form, "Hide").PerformClick();
            Check(protect.CheckState == CheckState.Indeterminate && form.SaveDraft() &&
                library.Load().Profiles[0].Rules[plain.Key].ProtectUniques, "bulk Hide preserves each protection choice");
            ButtonNamed(form, "Undo").PerformClick();
            form.ShowPicked(focus, new[] { focus });
            ButtonNamed(form, "Undo").PerformClick();
            Check(protect.Checked, "undo restores protection");
            ButtonNamed(form, "Redo").PerformClick();
        }
        using (var form = new LootEditor(store))
        {
            form.Open(work, false, false);
            Check(!Children(form).OfType<CheckBox>().Single(c => c.Text == "Plain").Checked &&
                Children(form).OfType<CheckBox>().Single(c => c.Text == "Exceptional").Checked,
                "variant selections survive restart");
            Children(form).OfType<LootBrowser>().Single().Locate("Sacred Focus");
            Check(!Children(form).OfType<CheckBox>().Single(c => c.AccessibleName == "Protect uniques").Checked,
                "the per-base unique choice survives restart");
        }
    }

    private static void UniqueEdits(FilterStore store)
    {
        var work = new Rectangle(-16000, -15000, 1280, 720);
        var library = new LootLibrary(store);
        var preset = LootPreset.Capture("Belt alert", new LootStyle { Sound = 6, Beam = "Red", Icon = "Star" }, true);
        library.Save(library.Load().WithPreset(null, preset));
        using (var form = new LootEditor(store))
        {
            form.Open(work, true, false);
            var browser = Children(form).OfType<LootBrowser>().Single();
            var list = (ListBox)form.Controls.Find("LootItems", true).Single();
            var search = (TextBox)form.Controls.Find("FindLoot", true).Single();
            var protect = Children(form).OfType<CheckBox>().Single(c => c.AccessibleName == "Protect uniques");
            var heavy = form.Catalog.Single(e => e.Key == "Gear:Heavy Belt");
            var utility = form.Catalog.Single(e => e.Key == "Gear:Utility Belt");
            Action<string> click = text => ButtonNamed(form, text).PerformClick();
            form.ShowPicked(heavy, new[] { heavy, utility });
            click("Select all");
            click("Hide");
            form.ShowPicked(heavy, new[] { heavy, utility });
            var uniques = (Button)form.Controls.Find("LootUniques", true).Single();
            Check(uniques.Visible && uniques.Text == "Uniques", "unique rules accessible after a screen pick");
            uniques.PerformClick();
            var selected = browser.Selection.Single();
            Check(selected.Key == "Unique:Heavy Belt" && selected.Name == "Unique Heavy Belt" &&
                selected.Category == "Uniques" && !selected.Gear && !protect.Visible &&
                !Children(form).OfType<ComboBox>().Single(c => c.AccessibleName == "Gear tier rule").Visible,
                "switching to a unique keeps the selected base without ordinary gear conditions");
            search.Text = "Belt";
            list.ClearSelected();
            for (int i = 0; i < list.Items.Count; i++)
            {
                string key = ((FilterEntry)list.Items[i]).Key;
                if (key == "Unique:Heavy Belt" || key == "Unique:Utility Belt") list.SetSelected(i, true);
            }
            Check(browser.Selection.Length == 2, "both unique belt bases are searchable");
            Dialog(form, "Browse all…", d => ButtonNamed(d, preset.Name).PerformClick());
            click("Apply");
            var rules = library.Load().Profiles.Single().Rules;
            string output = File.ReadAllText(store.Output);
            Check(rules.Count == 4, "two regular and two unique overrides");
            foreach (var belt in new[] { heavy, utility })
            {
                var regular = rules[belt.Key];
                var unique = rules["Unique:" + belt.Name];
                Check(regular.Hidden && regular.ProtectUniques && regular.PresetId == "" &&
                    !unique.Hidden && unique.PresetId == preset.Id && unique.Sound == 6 && unique.Icon == "Star" &&
                    LootGearMatchTest.First(output, belt.Name, "Unique", 1, null) == "Show" &&
                    LootGearMatchTest.First(output, belt.Name, "Rare", 82, 5) == "Hide",
                    "a linked unique preset preserves the ordinary hide on " + belt.Name);
            }
            click("Gear");
            search.Text = "Heavy Belt";
            Check(browser.Selection.Single().Key == heavy.Key && protect.Visible && protect.Checked,
                "return to the ordinary gear rule");
            click("My rules");
            search.Text = "Unique Heavy Belt";
            Check(list.Items.Count == 1 && browser.Selection.Single().Key == "Unique:Heavy Belt",
                "find a unique override independently in My rules");
            click("Use base");
            Check(form.SaveDraft() && list.Items.Count == 0, "remove just the unique override");
            rules = library.Load().Profiles.Single().Rules;
            Check(rules.Count == 3 && rules[heavy.Key].Hidden && rules["Unique:Utility Belt"].PresetId == preset.Id,
                "resetting one unique preserves the ordinary rule and the other belt");
            click("Undo");
            Check(form.SaveDraft() && library.Load().Profiles.Single().Rules["Unique:Heavy Belt"].PresetId == preset.Id,
                "undo restores the unique preset link");
            click("All");
            search.Text = "Heavy Belt";
            Check(list.Items.Count == 1 && browser.Selection.Single().Key == heavy.Key,
                "ordinary bulk searches exclude unique rows");
            search.Text = "unique heavy belt";
            Check(browser.Selection.Single().Key == heavy.UniqueKey, "explicit unique search in All");
            browser.Locate("Unique Utility Belt");
            Check(browser.Selection.Single().Key == utility.UniqueKey && !protect.Visible, "paste opens the unique version");
            click("Hide");
            click("Apply");
            string hidden = File.ReadAllText(store.Output);
            Check(LootGearMatchTest.First(hidden, utility.Name, "Unique", 85, 0) == "Hide" &&
                LootGearMatchTest.First(hidden, heavy.Name, "Unique", 85, 0) == "Show",
                "hiding one unique does not affect a second linked base");
        }
    }

    private static void TabletEdits(FilterStore store)
    {
        using (var form = new LootEditor(store))
        {
            form.Open(new Rectangle(-16000, -15000, 1280, 720), true, false);
            var browser = Children(form).OfType<LootBrowser>().Single();
            var list = (ListBox)form.Controls.Find("LootItems", true).Single();
            var search = (TextBox)form.Controls.Find("FindLoot", true).Single();
            var group = Children(browser).OfType<ComboBox>().Single();
            Action<string> click = text => ButtonNamed(form, text).PerformClick();
            var scan = LootLabelMatch.Resolver(form.Catalog, true);
            var tablet = scan("Irradiated Tablet");
            group.SelectedItem = "Tablets";
            Check(list.Items.Count == 8 && list.Items.Cast<FilterEntry>().All(e => e.Category == "Tablets"),
                "ordinary tablet bulk edits exclude unique rows");
            search.Text = "unique irradiated";
            Check(browser.Selection.Single().Key == tablet.UniqueKey, "explicit unique within the tablet category");
            search.Text = "irradiated";
            Check(browser.Selection.Single().Key == tablet.Key, "find ordinary irradiated tablet");
            click("Hide");
            form.ShowPicked(tablet, new[] { tablet, scan("Ritual Tablet") });
            click("Uniques");
            Check(browser.Selection.Single().Key == tablet.UniqueKey && group.Items.Contains("Tablets") &&
                !Children(form).OfType<CheckBox>().Single(c => c.AccessibleName == "Protect uniques").Visible,
                "pick a tablet and switch to its independent unique rule");
            group.SelectedItem = "Tablets";
            Check(list.Items.Count == 8 && list.Items.Cast<FilterEntry>().All(e => e.UniqueOnly),
                "all tablet bases in the unique family");
            search.Text = "paradise";
            Check(browser.Selection.Single().Key == tablet.UniqueKey, "unique tablet title lookup");
            click("Show");
            click("Apply");
            string output = File.ReadAllText(store.Output);
            Check(LootGearMatchTest.First(output, tablet.Name, "Unique", 80, null) == "Show" &&
                LootGearMatchTest.First(output, tablet.Name, "Magic", 80, null) == "Hide" &&
                !output.Contains("Visions of Paradise"), "apply only the tablet base and rarity");
            click("All");
            Check(browser.Selection.Single().Key == tablet.Key, "return to the ordinary tablet");
            search.Text = "the grand project";
            Check(list.Items.Count == 1 && browser.Selection.Single().Key == tablet.UniqueKey,
                "a different title opens the same shared unique rule from All");
            search.Text = "unique tablets";
            Check(list.Items.Count == 8 && list.Items.Cast<FilterEntry>().All(e => e.UniqueOnly),
                "explicit unique tablet bulk search");
            var named = scan("Freedom of Faith");
            form.ShowPicked(named, new[] { named, tablet });
            Check(browser.Selection.Single().Key == "Unique:Ritual Tablet", "a named pick opens the unique row");
            browser.Locate(LootGear.PastedName("Item Class: Tablet\nRarity: Unique\nClear Skies\nDelirium Tablet\n--------", form.Catalog));
            Check(browser.Selection.Single().Key == "Unique:Delirium Tablet", "paste an identified unique tablet");
            click("Gear");
            Check(!group.Items.Contains("Tablets"), "tablet rules stay outside gear");
        }
    }

    private static void RepeatReloads(FilterStore store)
    {
        File.WriteAllText(Path.Combine(store.Root, "poe2_production_Config.ini"),
            "item_filter=Poe2 Overlay.filter\nitem_filter_loaded_successfully=Poe2 Overlay.filter");
        var library = new LootLibrary(store);
        library.Apply(library.Load());
        var work = new Rectangle(-16000, -15000, 1280, 720);
        using (var form = new LootEditor(store))
        {
            var trap = form.Catalog.Single(e => e.Key == "Gear:Refined Trap");
            var buttons = Children(form).OfType<Button>().ToArray();
            var reload = buttons.Single(b => b.Name == "ReloadLoot");
            var apply = buttons.Single(b => b.Name == "ApplyLoot");
            var guidance = form.Controls.Find("LootGuidance", true).Single();
            int requests = 0;
            bool denyFocus = false;
            form.LeaveEditor += send =>
            {
                Check(send, "reload action requested");
                requests++;
                form.SetReloading(true);
                Check(!reload.Enabled && !apply.Enabled, "no second publish during focus transfer");
                if (!denyFocus) form.Hide();
                form.SetReloading(false, denyFocus ? "Focus transfer failed" : null);
            };
            Func<string, string> edit = action =>
            {
                int before = requests;
                form.Open(work, true, true);
                form.ShowPicked(trap, new[] { trap });
                buttons.Single(b => b.Text == action).PerformClick();
                Check(form.Visible && requests == before && reload.Enabled, "reopening allows a fresh reload");
                reload.PerformClick();
                Check(!form.Visible && requests == before + 1, "one reload per click for " + action);
                return File.ReadAllText(store.Output);
            };

            string backup = store.Output + ".bak";
            string divine = edit("Divine");
            Check(divine.Contains("BaseType == \"Refined Trap\"") && divine.Contains("PlayAlertSound 6 300"),
                "first pick applies the Divine preset");
            string hidden = edit("Hide");
            Check(hidden.Contains("Hide") && !hidden.Contains("PlayAlertSound") && File.ReadAllText(backup) == divine,
                "second pick hides the same base and backs up the styled rule");
            Check(edit("Show") == divine && File.ReadAllText(backup) == hidden,
                "third pick restores the style and backs up the hidden rule");
            form.Open(work, true, true);
            denyFocus = true;
            reload.PerformClick();
            Check(requests == 4 && form.Visible && reload.Enabled && apply.Enabled &&
                guidance.Text == "Focus transfer failed", "a denied handoff leaves a retry in the editor");
            denyFocus = false;
            reload.PerformClick();
            Check(requests == 5 && !form.Visible && guidance.Text != "Focus transfer failed" &&
                File.ReadAllText(store.Output) == divine && File.ReadAllText(backup) == hidden,
                "unchanged retry still requests a reload without rotating the backup");

            var garb = form.Catalog.Single(e => e.Key == "Gear:Assassin Garb");
            form.Open(work, true, true);
            form.ShowPicked(garb, new[] { garb });
            var controls = Children(form).ToArray();
            controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Gear tier rule").SelectedItem = "Hide below T4";
            controls.OfType<NumericUpDown>().Single(c => c.AccessibleName == "Min. item level").Value = 82;
            controls.OfType<CheckBox>().Single(c => c.AccessibleName == "Exceptional variant").Checked = false;
            Check(controls.Any(c => (c.AccessibleName ?? "").Contains("Hide Plain + Superior  ·  ilvl < 82 or below T4")),
                "variant selection keeps both Hide thresholds visible");
            reload.PerformClick();
            string applied = File.ReadAllText(store.Output);
            Check(requests == 6 && LootGearMatchTest.First(applied, garb.Name, "Normal", 80, null) == "Hide" &&
                LootGearMatchTest.First(applied, garb.Name, "Normal", 82, null) == "Hide" &&
                LootGearMatchTest.First(applied, garb.Name, "Rare", 82, 4, 20) == "Base" &&
                LootGearMatchTest.First(applied, garb.Name, "Normal", 80, null, 0, 3) == "Base" &&
                LootGearMatchTest.First(applied, garb.Name, "Unique", 80, null) == "Base",
                "tiered Hide applies both minimums without hiding exceptional or unique garbs");
            form.Open(work, true, true);
            form.ShowPicked(garb, new[] { garb });
            reload.PerformClick();
            Check(requests == 7 && File.ReadAllText(store.Output) == applied && File.ReadAllText(backup) == divine,
                "reapplying the garb rule sends one more reload and preserves the previous filter");
        }
    }

    private static void Clicks()
    {
        var first = new LootScreenHit(new Rectangle(200, 50, 100, 24), new FilterEntry { Key = "A" });
        var next = new LootScreenHit(new Rectangle(200, 74, 180, 24), new FilterEntry { Key = "B" });
        var conflict = new LootScreenHit(new Rectangle(290, 50, 20, 30), new FilterEntry { Key = "C" });
        var hits = new[] { first, next, conflict };
        var down = new Point(216, 73);
        Check(LootPicker.ClickTarget(hits, down, new Point(217, 72)) == first &&
            LootPicker.ClickTarget(hits, down, new Point(217, 75)) == null &&
            LootPicker.HitAt(hits, new Point(292, 60)) == null && LootPicker.HitAt(hits, Point.Empty) == null,
            "down and up must be on one unambiguous label");
        var screen = new Rectangle(0, 0, 700, 350);
        var tag = LootPicker.NameBox(next.Bounds, new Size(140, 28), screen, new Rectangle(390, 60, 160, 60), hits, 12);
        Check(!tag.IsEmpty && tag.Right < next.Bounds.Left && hits.All(h => !h.Bounds.IntersectsWith(tag)),
            "avoid the toolbar and adjacent labels");
        Check(LootPicker.DragBox(new Point(70, 45), new Point(-5, 23), screen.Size) == new Rectangle(0, 23, 70, 22)
            && LootPicker.DragBox(down, new Point(217, 75), screen.Size).IsEmpty,
            "clip reversed drags and ignore tiny gestures");
    }

    internal static void Run()
    {
        var items = FilterCatalog.Editor(null);
        Check(LootGear.PastedName("Rarity: Magic\nFine Heavy Belt of Thorns\n--------\nItem Level: 83", items) == "Heavy Belt" &&
            LootGear.PastedName("Rarity: Unique\nExample\nHeavy Belt\n--------\nItem Level: 83", items) == "Unique Heavy Belt" &&
            LootGear.PastedName("Rarity: Unique\nUtility Belt\n--------\nUnidentified", items) == "Unique Utility Belt" &&
            LootGear.PastedName("Rarity: Unique\nIrradiated Tablet\n--------\nUnidentified", items) == "Unique Irradiated Tablet" &&
            LootGear.PastedName("Rarity: Magic\nFine Ritual Tablet of Fortune\n--------", items) == "Ritual Tablet" &&
            LootGear.PastedName("Rarity: Currency\nDivine Orb\n--------\nStack Size: 2/10", items) == "Divine Orb" &&
            LootGear.PastedName("Rarity: Gem\nUncut Skill Gem\n--------\nLevel: 18", items) == "Uncut Skill Gem (Level 18)" &&
            LootGear.PastedName("ordinary text", items) == null, "manual item lookup");
        string temp = Path.Combine(Path.GetTempPath(), "Poe2LootUi-" + Guid.NewGuid().ToString("N"));
        string repeat = Path.Combine(temp, "repeat");
        Directory.CreateDirectory(repeat);
        string rarity = Path.Combine(temp, "rarity");
        Directory.CreateDirectory(rarity);
        string gallery = Path.Combine(temp, "gallery");
        Directory.CreateDirectory(gallery);
        string variants = Path.Combine(temp, "variants");
        Directory.CreateDirectory(variants);
        string uniques = Path.Combine(temp, "uniques");
        Directory.CreateDirectory(uniques);
        string shared = Directory.CreateDirectory(Path.Combine(temp, "shared")).FullName;
        string tablets = Directory.CreateDirectory(Path.Combine(temp, "tablets")).FullName;
        try
        {
            Exercise(new FilterStore(temp, Path.Combine(temp, "draft.json")));
            Clicks();
            ScreenEdits(new FilterStore(temp, Path.Combine(temp, "picker.json")));
            TiersAndPreviews(new FilterStore(temp, Path.Combine(temp, "tier.json")));
            RepeatReloads(new FilterStore(repeat, Path.Combine(repeat, "draft.json")));
            RarityEdits(new FilterStore(rarity, Path.Combine(rarity, "draft.json")));
            Gallery(new FilterStore(gallery, Path.Combine(gallery, "draft.json")));
            SharedPresets(new FilterStore(gallery, Path.Combine(gallery, "shared.json")));
            SharedProfile(new FilterStore(shared, Path.Combine(shared, "draft.json")));
            LinkedPresets(new FilterStore(gallery, Path.Combine(gallery, "linked.json")));
            VariantEdits(new FilterStore(variants, Path.Combine(variants, "draft.json")));
            UniqueEdits(new FilterStore(uniques, Path.Combine(uniques, "draft.json")));
            TabletEdits(new FilterStore(tablets, Path.Combine(tablets, "draft.json")));
        }
        finally
        {
            foreach (string folder in new[] { repeat, rarity, gallery, variants, uniques, shared, tablets, temp })
            {
                foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
                Directory.Delete(folder);
            }
        }
        Console.WriteLine("PASS  Loot picks, presets, search, styling, batch edits, undo, draft recovery and reload safeguards.");
    }
}
