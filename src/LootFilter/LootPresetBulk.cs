using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class LootEditor
{
    private bool HasLinkedRules { get { return Profile.Rules.Values.Any(r => !String.IsNullOrEmpty(r.PresetId)); } }

    // A preset can span several profiles. Rule edits and Undo belong only to
    // the current profile, unlike editing the saved style itself.
    private bool EditLinkedRules(Form owner)
    {
        inspector.ValidateChildren(ValidationConstraints.Visible | ValidationConstraints.Enabled);
        var links = Profile.Rules.Where(p => !String.IsNullOrEmpty(p.Value.PresetId)).ToLookup(p => p.Value.PresetId);
        var presets = book.Presets.Where(p => links.Contains(p.Id))
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        if (presets.Length == 0) return false;
        var current = browser.Selection.Select(item => {
            LootRule rule;
            return Profile.Rules.TryGetValue(item.Key, out rule) ? rule.PresetId : "";
        }).Distinct().ToArray();

        using (var dialog = PresetWindow("Edit linked rules", 452, 416))
        {
            var scope = LootTheme.Label("Profile  ·  " + Profile.Name, 9, true);
            scope.ForeColor = LootTheme.Accent;
            scope.AutoSize = false;
            scope.AutoEllipsis = true;
            scope.SetBounds(Px(16), Px(55), Px(241), Px(23));
            var all = LootTheme.Button("Select all");
            all.SetBounds(Px(266), Px(48), Px(92), Px(28));
            var clear = LootTheme.Button("Clear");
            clear.SetBounds(Px(366), Px(48), Px(70), Px(28));
            var list = new CheckedListBox {
                AccessibleName = "Linked presets", CheckOnClick = true, IntegralHeight = false,
                BackColor = LootTheme.Panel, ForeColor = LootTheme.Text, BorderStyle = BorderStyle.None,
                HorizontalScrollbar = true, UseTabStops = false
            };
            list.SetBounds(Px(16), Px(86), Px(420), Px(130));
            for (int i = 0; i < presets.Length; i++)
            {
                var p = presets[i];
                int count = links[p.Id].Count();
                var levels = links[p.Id].Where(LootPresetLevels.IsShownGear)
                    .Select(pair => pair.Value.MinLevel).Distinct().ToArray();
                string detail = levels.Length == 0 ? "" : levels.Length > 1 ? "   ·   Mixed ilvls" :
                    levels[0] == 1 ? "   ·   Any ilvl" : "   ·   ilvl " + levels[0] + "+";
                list.Items.Add(p.Name + "   ·   " + count.ToString("N0") + (count == 1 ? " rule" : " rules") + detail,
                    presets.Length == 1 || current.Length == 1 && p.Id == current[0]);
            }
            var summary = LootTheme.Label("", 9, true);
            summary.Location = new Point(Px(16), Px(227));
            var label = LootTheme.Label("Default ilvl");
            label.Location = new Point(Px(16), Px(263));
            var level = new NumericUpDown {
                AccessibleName = "Linked gear minimum item level", Minimum = 1, Maximum = 100, Value = 81,
                BackColor = LootTheme.Panel, ForeColor = LootTheme.Text, TextAlign = HorizontalAlignment.Center
            };
            level.SetBounds(Px(90), Px(259), Px(65), level.PreferredHeight);
            var require = new CheckBox {
                Text = "Require this ilvl for OR show tiers too", Checked = false,
                AutoSize = true, Location = new Point(Px(174), Px(262))
            };
            var note = LootTheme.Label("Set ilvl changes only shown gear and keeps per-rarity overrides.\nSelect linked opens the matching items in My rules for other edits.");
            note.ForeColor = LootTheme.Muted;
            note.AutoSize = false;
            note.SetBounds(Px(16), Px(300), Px(420), Px(58));
            var cancel = LootTheme.Button("Cancel");
            cancel.DialogResult = DialogResult.Cancel;
            cancel.SetBounds(Px(16), Px(366), Px(84), Px(34));
            var select = LootTheme.Button("Select linked");
            select.DialogResult = DialogResult.Yes;
            select.SetBounds(Px(146), Px(366), Px(136), Px(34));
            var set = LootTheme.Button("");
            set.DialogResult = DialogResult.OK;
            LootTheme.Emphasize(set, LootTheme.Mint);
            set.SetBounds(Px(290), Px(366), Px(146), Px(34));
            dialog.Controls.AddRange(new Control[] { scope, all, clear, list, summary, label, level, require, note,
                cancel, select, set });

            // ItemCheck fires before the control updates its checked indices.
            // Include the pending click even when the player immediately saves.
            string[] ids = null;
            int chosenLevel = 81;
            Action<ItemCheckEventArgs> refresh = pending => {
                ids = presets.Where((p, i) => pending != null && pending.Index == i ?
                    pending.NewValue == CheckState.Checked : list.GetItemChecked(i)).Select(p => p.Id).ToArray();
                int total = ids.Sum(id => links[id].Count());
                // Value commits only after focus leaves a typed spinner. A new
                // value must be able to enable the button before that click.
                bool valid = Int32.TryParse(level.Text, out chosenLevel) &&
                    chosenLevel >= level.Minimum && chosenLevel <= level.Maximum;
                int changes = valid ? LootPresetLevels.Count(Profile, ids, chosenLevel, require.Checked) : 0;
                summary.Text = String.Format("{0:N0} linked   ·   {1:N0} gear {2} will change", total, changes,
                    changes == 1 ? "rule" : "rules");
                set.Text = valid ? "Set ilvl " + chosenLevel : "Set ilvl";
                set.Enabled = changes > 0;
                select.Enabled = total > 0;
            };
            bool changing = false;
            Action<bool> checkAll = value => {
                changing = true;
                for (int i = 0; i < presets.Length; i++) list.SetItemChecked(i, value);
                changing = false;
                refresh(null);
            };
            all.Click += delegate { checkAll(true); };
            clear.Click += delegate { checkAll(false); };
            list.ItemCheck += (s, e) => { if (!changing) refresh(e); };
            require.CheckedChanged += delegate { refresh(null); };
            level.TextChanged += delegate { refresh(null); };
            refresh(null);
            dialog.ActiveControl = list;
            var result = dialog.ShowDialog(owner);
            if (result == DialogResult.Yes)
            {
                browser.ShowLinkedRules(ids.SelectMany(id => links[id]).Select(pair => pair.Key).ToArray());
                Report("Selected linked items in My rules. Edits affect the selected rows.");
                return true;
            }
            if (result != DialogResult.OK || !set.Enabled) return false;
            Remember();
            int countChanged = LootPresetLevels.Set(Profile, ids, chosenLevel, require.Checked);
            browser.RefreshRows(false);
            Inspect();
            MarkDraft();
            Report("Set ilvl " + chosenLevel + " on " + countChanged.ToString("N0") +
                (countChanged == 1 ? " gear rule." : " gear rules.") + " Apply to update the game filter.");
            return true;
        }
    }
}
