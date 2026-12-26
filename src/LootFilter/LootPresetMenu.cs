using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class LootEditor
{
    private int presetTab = -1;

    // Open over the item list so the selected item's preview stays visible.
    private Form PresetWindow(string title, int width, int height)
    {
        var dialog = new Form { Text = title, Font = Font, BackColor = LootTheme.Bg, ForeColor = LootTheme.Text,
            ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
            AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(Px(width), Px(height)) };
        var area = browser.RectangleToScreen(browser.ClientRectangle);
        var bounds = RectangleToScreen(ClientRectangle);
        dialog.Location = new Point(Math.Max(bounds.Left, area.Left + (area.Width - dialog.Width) / 2),
            Math.Max(bounds.Top, Math.Min(bounds.Bottom - dialog.Height, area.Top + (area.Height - dialog.Height) / 2)));
        dialog.Paint += delegate(object sender, PaintEventArgs e) {
            ControlPaint.DrawBorder(e.Graphics, dialog.ClientRectangle, LootTheme.Accent, ButtonBorderStyle.Solid);
        };
        var heading = LootTheme.Label(title, 13, true);
        heading.Location = new Point(Px(15), Px(12));
        var close = LootTheme.Button("Esc    ×");
        close.SetBounds(Px(width - 84), Px(11), Px(68), Px(27));
        close.DialogResult = DialogResult.Cancel;
        dialog.CancelButton = close;
        dialog.Controls.AddRange(new Control[] { heading, close });
        return dialog;
    }

    private static string EffectsText(LootStyle style)
    {
        string alert = style.CustomSound != "" ? style.CustomSound :
            style.Sound != 0 ? "Alert " + style.Sound : style.Mute ? "Silent" : "No alert";
        string marker = style.Icon == "None" ? "No icon" : style.IconColor + " " + style.Icon;
        return marker + "  ·  " + alert;
    }

    private void BrowsePresets()
    {
        inspector.ValidateChildren(ValidationConstraints.Visible | ValidationConstraints.Enabled);
        using (var dialog = PresetWindow("Loot presets", 452, 368))
        using (var help = new ToolTip())
        {
            var tabs = new[] { LootTheme.Button("Colors"), LootTheme.Button("Full styles"), LootTheme.Button("") };
            var hint = LootTheme.Label("");
            hint.ForeColor = LootTheme.Muted;
            hint.Location = new Point(Px(16), Px(90));
            var grid = new Panel { AutoScroll = true };
            grid.SetBounds(Px(16), Px(119), Px(420), Px(232));
            dialog.Controls.AddRange(new Control[] { hint, grid });
            LootPreset chosen = null;
            Action<int> show = null;
            show = tab => {
                presetTab = tab;
                bool custom = tab == 2, colors = tab == 0;
                tabs[2].Text = "My presets (" + book.Presets.Count + ")";
                for (int i = 0; i < tabs.Length; i++)
                {
                    tabs[i].ForeColor = tab == i ? LootTheme.Bg : LootTheme.Text;
                    tabs[i].BackColor = tab == i ? LootTheme.Accent : LootTheme.Raised;
                    tabs[i].FlatAppearance.MouseOverBackColor = tab == i ? LootTheme.Accent : LootTheme.Edge;
                }
                hint.Text = colors ? "Change label colors and size. Keep the current effects and sounds." :
                    custom ? "Choose a preset to apply it. Edit to rename, replace or delete it." :
                    "Change the label, beam, map icon and sounds together.";
                grid.SuspendLayout();
                help.RemoveAll();
                while (grid.Controls.Count > 0) grid.Controls[0].Dispose();
                grid.AutoScrollPosition = Point.Empty;
                var items = colors ? LootPreset.Colors : !custom ? LootPreset.Full :
                    book.Presets.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
                int columns = colors ? 4 : 2, step = colors ? 107 : items.Length > 8 ? 203 : 214;
                if (items.Length == 0)
                {
                    var empty = LootTheme.Label("Save the current preview to use it in any profile.");
                    empty.Location = new Point(Px(70), Px(63));
                    var add = LootTheme.Button("+ Save preset");
                    add.ForeColor = LootTheme.Mint;
                    add.SetBounds(Px(137), Px(96), Px(146), Px(34));
                    add.Click += delegate { if (ManagePreset(dialog, null)) show(2); };
                    grid.Controls.AddRange(new Control[] { empty, add });
                }
                for (int i = 0; i < items.Length; i++)
                {
                    var preset = items[i];
                    int x = i % columns * step, y = i / columns * (colors ? 48 : 59);
                    int width = step - 8;
                    var tile = LootTheme.Button(preset.Name);
                    tile.AutoEllipsis = true;
                    tile.AccessibleName = "Apply " + preset.Name;
                    tile.SetBounds(Px(x), Px(y), Px(width - (custom ? 50 : 0)), Px(colors ? 40 : 32));
                    LootTheme.StyleButton(tile, preset.Style);
                    string detail = preset.Effects ? EffectsText(preset.Style) : "Label only";
                    help.SetToolTip(tile, preset.Name + "  ·  Size " + preset.Style.FontSize +
                        (preset.Effects ? "\nBeam " + preset.Style.Beam + "  ·  " + detail +
                            (preset.Style.Mute ? "\nDrop sound muted" : "") : "\nKeeps effects and sounds"));
                    tile.Click += delegate { chosen = preset; dialog.DialogResult = DialogResult.OK; };
                    grid.Controls.Add(tile);
                    if (!colors)
                    {
                        var caption = LootTheme.Label(detail);
                        caption.AutoSize = false;
                        caption.AutoEllipsis = true;
                        caption.ForeColor = LootTheme.Muted;
                        caption.TextAlign = ContentAlignment.MiddleCenter;
                        caption.SetBounds(Px(x), Px(y + 32), Px(width), Px(21));
                        grid.Controls.Add(caption);
                    }
                    if (custom)
                    {
                        var edit = LootTheme.Button("Edit");
                        edit.AccessibleName = "Edit " + preset.Name;
                        edit.SetBounds(Px(x + width - 46), Px(y), Px(46), Px(32));
                        edit.Click += delegate { if (ManagePreset(dialog, preset)) show(2); };
                        grid.Controls.Add(edit);
                    }
                }
                grid.ResumeLayout(true);
            };
            for (int i = 0; i < tabs.Length; i++)
            {
                int tab = i;
                tabs[i].SetBounds(Px(16 + i * 142), Px(50), Px(136), Px(31));
                tabs[i].Click += delegate { show(tab); };
                dialog.Controls.Add(tabs[i]);
            }
            show(presetTab < 0 ? (book.Presets.Count == 0 ? 0 : 2) : presetTab);
            dialog.ActiveControl = tabs[presetTab];
            if (dialog.ShowDialog(this) == DialogResult.OK && chosen != null) inspector.ApplyPreset(chosen);
        }
    }

    private bool ManagePreset(Form owner, LootPreset previous)
    {
        inspector.ValidateChildren(ValidationConstraints.Visible | ValidationConstraints.Enabled);
        var current = inspector.CurrentStyle;
        bool editing = previous != null;
        using (var dialog = PresetWindow(editing ? "Edit preset" : "Save preset", 410, editing ? 298 : 266))
        {
            var label = LootTheme.Label("Preset name");
            label.Location = new Point(Px(16), Px(51));
            var name = new TextBox { AccessibleName = "Preset name", MaxLength = LootPreset.NameLimit,
                BackColor = LootTheme.Raised, ForeColor = LootTheme.Text, BorderStyle = BorderStyle.FixedSingle,
                Text = editing ? previous.Name : "" };
            name.SetBounds(Px(16), Px(72), Px(378), name.PreferredHeight);
            var hint = LootTheme.Label("");
            hint.Location = new Point(Px(16), Px(100));
            var sample = LootTheme.Label("", 10, true);
            sample.AutoSize = false;
            sample.TextAlign = ContentAlignment.MiddleCenter;
            sample.AutoEllipsis = true;
            sample.SetBounds(Px(16), Px(128), Px(378), Px(37));
            var replace = new CheckBox { Text = "Replace with the current item's style", Visible = editing,
                AutoSize = true, Location = new Point(Px(16), Px(176)) };
            int offset = editing ? 32 : 0;
            var effects = new CheckBox { Text = "Include beam, map icon and sound settings",
                AutoSize = true, Location = new Point(Px(16), Px(176 + offset)) };
            var saved = LootTheme.Label(editing && previous.Effects ? EffectsText(previous.Style) : "Label colors and size only");
            saved.ForeColor = LootTheme.Muted;
            saved.AutoSize = false;
            saved.AutoEllipsis = true;
            saved.SetBounds(Px(16), Px(176 + offset), Px(378), Px(24));
            var remove = LootTheme.Button("Delete");
            remove.Visible = editing;
            remove.ForeColor = LootTheme.Rose;
            remove.SetBounds(Px(16), Px(217 + offset), Px(80), Px(32));
            var save = LootTheme.Button("Save");
            LootTheme.Emphasize(save, LootTheme.Mint);
            save.SetBounds(Px(284), Px(217 + offset), Px(110), Px(32));
            var cancel = LootTheme.Button("Cancel");
            cancel.DialogResult = DialogResult.Cancel;
            cancel.SetBounds(Px(190), Px(217 + offset), Px(86), Px(32));
            Action validate = delegate {
                string value = name.Text.Trim();
                bool unique = !book.Presets.Any(p => p != previous && String.Equals(value, p.Name, StringComparison.OrdinalIgnoreCase));
                bool valid = unique && LootPreset.ValidName(value);
                hint.ForeColor = value.Length == 0 || valid ? LootTheme.Muted : LootTheme.Rose;
                hint.Text = value.Length == 0 || valid ? "Available in every profile on this PC." : "Choose a different preset name.";
                sample.Text = value.Length == 0 ? "Label preview" : value;
                save.Enabled = valid && (!editing || replace.Checked || value != previous.Name);
            };
            Action update = delegate {
                bool useCurrent = !editing || replace.Checked;
                var style = useCurrent ? current : previous.Style;
                sample.BackColor = ColorTranslator.FromHtml(style.BackgroundColor);
                sample.ForeColor = ColorTranslator.FromHtml(style.TextColor);
                saved.Visible = !useCurrent;
                effects.Visible = useCurrent;
                effects.Checked = useCurrent || previous.Effects;
                save.Text = !editing ? "Save" : replace.Checked ? "Replace" : "Rename";
                validate();
            };
            name.TextChanged += delegate { validate(); };
            replace.CheckedChanged += delegate { update(); };
            sample.Paint += delegate(object sender, PaintEventArgs e) {
                var style = !editing || replace.Checked ? current : previous.Style;
                ControlPaint.DrawBorder(e.Graphics, sample.ClientRectangle,
                    ColorTranslator.FromHtml(style.BorderColor), ButtonBorderStyle.Solid);
            };
            update();
            Action<LootPreset> commit = next => {
                if (SavePresetChange(previous, next)) dialog.DialogResult = DialogResult.OK;
                else
                {
                    hint.ForeColor = LootTheme.Rose;
                    hint.Text = "Couldn't save. Check the editor message and try again.";
                }
            };
            remove.Click += delegate {
                if (MessageBox.Show(dialog, "Delete “" + previous.Name + "” from all profiles? Existing rules stay unchanged.",
                    "Delete preset", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                    commit(null);
            };
            save.Click += delegate {
                if (replace.Checked && MessageBox.Show(dialog, "Replace the saved style for “" + previous.Name +
                    "”? Existing rules stay unchanged.", "Replace preset", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                commit(LootPreset.Capture(name.Text, editing && !replace.Checked ? previous.Style : current, effects.Checked));
            };
            dialog.Controls.AddRange(new Control[] { label, name, hint, sample, replace, effects, saved, remove, cancel, save });
            dialog.AcceptButton = save;
            dialog.ActiveControl = name;
            name.SelectAll();
            return dialog.ShowDialog(owner) == DialogResult.OK;
        }
    }

    private bool SavePresetChange(LootPreset previous, LootPreset next)
    {
        // Keep this library independent of per-profile Undo and the game file.
        var before = book.Presets;
        book.Presets = new List<LootPreset>(before);
        if (previous != null) book.Presets.Remove(previous);
        if (next != null) book.Presets.Add(next);
        try { library.Save(book); }
        catch (Exception ex)
        {
            book.Presets = before;
            Report("Preset change failed. " + ex.Message, true);
            return false;
        }
        draft.Stop();
        unsaved = false;
        presetTab = 2;
        Report(next == null ? "Preset deleted. Existing rules are unchanged." :
            "Saved “" + next.Name + "”. Find it in Browse all → My presets.");
        return true;
    }
}
