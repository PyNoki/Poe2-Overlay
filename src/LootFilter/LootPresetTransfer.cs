using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class LootEditor
{
    private const string PresetFileFilter = "Poe2 Overlay presets (*.poe2presets)|*.poe2presets";

    private bool ExportPresets(Form owner)
    {
        return book.Presets.Count > 0 && ReviewPresets(owner, null);
    }

    private bool LoadPresets(Form owner)
    {
        using (var picker = new OpenFileDialog {
            Title = "Load loot presets", RestoreDirectory = true,
            Filter = PresetFileFilter + "|Older loot editor backups (*.json)|*.json",
            CheckFileExists = true, Multiselect = false })
        {
            if (picker.ShowDialog(owner) != DialogResult.OK) return false;
            LootPresetFile file;
            try { file = LootPresetFile.Load(picker.FileName); }
            catch (Exception ex)
            {
                MessageBox.Show(owner, ex.Message, "Cannot load presets", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            return ReviewPresets(owner, file);
        }
    }

    // Loading stages an independent library. The current selection doesn't
    // receive a preset until the player clicks its tile in My presets.
    private string ImportPresets(Form owner, LootPresetFile file, bool update)
    {
        int missing = file.MissingSounds(store.Root);
        if (missing > 0 && MessageBox.Show(owner, "Unavailable custom alerts: " + missing +
            ".\n\nLoad the affected presets without these alerts? You can choose a new sound in Edit.",
            "Missing sounds", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
            != DialogResult.Yes) return null;
        var result = LootPresetImport.Save(book, file, store.Root, update, missing > 0, library.Save);
        AcceptPresets(result.Book, false);
        return result.Added + " added  ·  " + result.Updated + " updated  ·  " + result.Skipped +
            " unchanged. " + (result.Updated > 0 ? "Apply to update the game filter." : "See My presets.");
    }

    private string SavePresetFile(Form owner, LootPreset[] selected, bool includeSounds)
    {
        using (var picker = new SaveFileDialog {
            Title = "Save presets for sharing or backup", RestoreDirectory = true,
            Filter = PresetFileFilter, DefaultExt = "poe2presets", OverwritePrompt = true,
            FileName = "Poe2 presets " + DateTime.Now.ToString("yyyy-MM-dd") + ".poe2presets" })
        {
            if (picker.ShowDialog(owner) != DialogResult.OK) return null;
            LootPresetFile.Save(picker.FileName, selected, store.Root, includeSounds);
            return "Saved " + selected.Length + (selected.Length == 1 ? " preset to " : " presets to ") +
                Path.GetFileName(picker.FileName) + ".";
        }
    }

    internal bool ReviewPresets(Form owner, LootPresetFile incoming)
    {
        bool load = incoming != null;
        var entries = (load ? incoming.Presets : book.Presets)
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        using (var dialog = PresetWindow(load ? "Load presets" : "Export presets", 452, 412))
        {
            var summary = LootTheme.Label("", 9, true);
            summary.ForeColor = LootTheme.Accent;
            summary.Location = new Point(Px(16), Px(55));
            var all = LootTheme.Button("Select all");
            all.SetBounds(Px(266), Px(48), Px(92), Px(28));
            var none = LootTheme.Button("Clear");
            none.SetBounds(Px(366), Px(48), Px(70), Px(28));
            var list = new CheckedListBox {
                AccessibleName = "Presets to " + (load ? "load" : "export"),
                BackColor = LootTheme.Panel, ForeColor = LootTheme.Text, BorderStyle = BorderStyle.None,
                IntegralHeight = false, HorizontalScrollbar = true, CheckOnClick = true, UseTabStops = false
            };
            list.SetBounds(Px(16), Px(86), Px(420), Px(180));
            var names = book.Presets.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
            var matches = new bool[entries.Length];
            var links = new int[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                var p = entries[i];
                LootPreset existing;
                if (load && names.TryGetValue(p.Name, out existing))
                {
                    matches[i] = true;
                    links[i] = LinkedCount(existing);
                }
                list.Items.Add(p.Name + (matches[i] ? "  ·  Same name" : "") + "  ·  " +
                    (p.Effects ? EffectsText(p.Style) : "Label only"), true);
            }
            var option = new CheckBox {
                AutoSize = true, Checked = !load,
                Text = load ? "Update same-name presets and their linked items" : "Include custom MP3 and WAV files",
                Location = new Point(Px(16), Px(276))
            };
            var note = LootTheme.Label("");
            note.AutoSize = false;
            note.SetBounds(Px(16), Px(302), Px(420), Px(54));
            var cancel = LootTheme.Button("Cancel");
            cancel.SetBounds(Px(200), Px(364), Px(90), Px(32));
            cancel.DialogResult = DialogResult.Cancel;
            var commit = LootTheme.Button(load ? "Load presets" : "Save file…");
            LootTheme.Emphasize(commit, LootTheme.Mint);
            commit.SetBounds(Px(298), Px(364), Px(138), Px(32));
            dialog.Controls.AddRange(new Control[] { summary, all, none, list, option, note, cancel, commit });
            Action refreshState = delegate {
                var indices = list.CheckedIndices.Cast<int>().ToArray();
                summary.Text = indices.Length + " of " + entries.Length + " selected";
                commit.Enabled = indices.Length > 0;
                note.ForeColor = LootTheme.Muted;
                if (load)
                {
                    int same = indices.Count(i => matches[i]);
                    option.Enabled = same > 0;
                    bool replace = option.Enabled && option.Checked;
                    note.ForeColor = replace ? LootTheme.Gold : LootTheme.Muted;
                    note.Text = replace ? same + " matching names. Up to " + indices.Sum(i => links[i]) +
                        " linked items across profiles may change. Apply separately." :
                        "Keep both versions when styles differ. Identical copies are skipped. Item rules stay separate.";
                    int bundled = indices.Length == 0 ? 0 : incoming.Select(indices.Select(i => entries[i])).SoundCount;
                    if (bundled > 0) note.Text += "\nCustom alerts to load: " + bundled + ".";
                }
                else
                {
                    option.Enabled = indices.Any(i => entries[i].Effects && entries[i].Style.CustomSound != "");
                    note.Text = "Save the selected styles in one shareable file. Profiles and item rules stay private." +
                        (option.Enabled && !option.Checked ? " Custom alerts will need matching files." : "");
                }
            };
            bool changing = false;
            Action<bool> checkAll = value => {
                changing = true;
                for (int i = 0; i < entries.Length; i++) list.SetItemChecked(i, value);
                changing = false;
                refreshState();
            };
            all.Click += delegate { checkAll(true); };
            none.Click += delegate { checkAll(false); };
            // ItemCheck fires before the CheckedIndices collection changes.
            list.ItemCheck += delegate { if (!changing) dialog.BeginInvoke(refreshState); };
            option.CheckedChanged += delegate { refreshState(); };
            commit.Click += delegate {
                var selected = list.CheckedIndices.Cast<int>().Select(i => entries[i]).ToArray();
                if (selected.Length == 0) return;
                string message;
                try
                {
                    message = load ? ImportPresets(dialog, incoming.Select(selected), option.Checked && option.Enabled) :
                        SavePresetFile(dialog, selected, option.Checked && option.Enabled);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(dialog, ex.Message, load ? "Cannot load presets" : "Cannot export presets",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (message == null) return;
                Report(message);
                dialog.DialogResult = DialogResult.OK;
            };
            refreshState();
            dialog.ActiveControl = list;
            return dialog.ShowDialog(owner) == DialogResult.OK;
        }
    }
}
