using System;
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
        using (var dialog = PresetWindow("Loot presets", 452, 412))
        using (var help = new ToolTip())
        {
            var tabs = new[] { LootTheme.Button("Colors"), LootTheme.Button("Full styles"), LootTheme.Button("") };
            var hint = LootTheme.Label("");
            hint.ForeColor = LootTheme.Muted;
            hint.AutoSize = false;
            hint.AutoEllipsis = true;
            hint.SetBounds(Px(16), Px(90), Px(420), Px(22));
            var grid = new Panel { AutoScroll = true };
            grid.SetBounds(Px(16), Px(119), Px(420), Px(232));
            var export = LootTheme.Button("Export presets…");
            var load = LootTheme.Button("Load presets…");
            var linked = LootTheme.Button("Edit linked rules…");
            linked.SetBounds(Px(16), Px(364), Px(144), Px(32));
            export.SetBounds(Px(168), Px(364), Px(134), Px(32));
            load.SetBounds(Px(310), Px(364), Px(126), Px(32));
            linked.ForeColor = LootTheme.Accent;
            export.ForeColor = load.ForeColor = LootTheme.Mint;
            dialog.Controls.AddRange(new Control[] { hint, grid, linked, export, load });
            LootPreset chosen = null;
            Action<int> show = null;
            show = tab => {
                presetTab = tab;
                bool custom = tab == 2, colors = tab == 0;
                tabs[2].Text = "My presets (" + book.Presets.Count + ")";
                export.Enabled = book.Presets.Count > 0;
                linked.Enabled = HasLinkedRules;
                for (int i = 0; i < tabs.Length; i++)
                {
                    tabs[i].ForeColor = tab == i ? LootTheme.Bg : LootTheme.Text;
                    tabs[i].BackColor = tab == i ? LootTheme.Accent : LootTheme.Raised;
                    tabs[i].FlatAppearance.MouseOverBackColor = tab == i ? LootTheme.Accent : LootTheme.Edge;
                }
                hint.Text = colors ? "Change label colors and size. Keep the current effects and sounds." :
                    custom ? "Click a preset to link it. Edit changes all items using that preset." :
                    "Change the label, beam, map icon and sounds together.";
                grid.SuspendLayout();
                help.RemoveAll();
                help.SetToolTip(linked, "Choose presets to edit their linked items in the current profile.");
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
                        (custom ? "\nLinked items across profiles  ·  " + LinkedCount(preset).ToString("N0") : "") +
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
            linked.Click += delegate { if (EditLinkedRules(dialog)) dialog.DialogResult = DialogResult.Cancel; };
            export.Click += delegate { if (ExportPresets(dialog)) hint.Text = status.Text; };
            load.Click += delegate {
                if (!LoadPresets(dialog)) return;
                show(2);
                hint.Text = status.Text;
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
        int linked = editing ? LinkedCount(previous) : 0;
        string count = linked.ToString("N0") + (linked == 1 ? " linked item" : " linked items");
        string info = editing ? "Saving updates " + count + " across all profiles. Apply to update PoE2." :
            "Selected rules with this style will follow future changes to the preset.";
        int height = editing ? Math.Max(340, Math.Min(530, (int)(ClientSize.Height / scale))) : 246;
        using (var dialog = PresetWindow(editing ? "Edit preset" : "Save preset", 452, height))
        {
            var label = LootTheme.Label("Preset name");
            label.Location = new Point(Px(16), Px(51));
            var name = new TextBox { AccessibleName = "Preset name", MaxLength = LootPreset.NameLimit,
                BackColor = LootTheme.Raised, ForeColor = LootTheme.Text, BorderStyle = BorderStyle.FixedSingle,
                Text = editing ? previous.Name : "" };
            name.SetBounds(Px(112), Px(48), Px(324), name.PreferredHeight);
            var hint = LootTheme.Label("");
            hint.AutoSize = false;
            hint.SetBounds(Px(16), Px(77), Px(420), Px(32));
            var effects = new CheckBox { Text = "Include beam, map icon and sound",
                Checked = !editing || previous.Effects, AccessibleName = "Include effects",
                AutoSize = true, Location = new Point(Px(16), Px(editing ? 112 : 162)) };
            var save = LootTheme.Button("Save");
            LootTheme.Emphasize(save, LootTheme.Mint);
            save.SetBounds(Px(302), Px(height - 49), Px(134), Px(32));
            var cancel = LootTheme.Button("Cancel");
            cancel.DialogResult = DialogResult.Cancel;
            cancel.SetBounds(Px(208), Px(height - 49), Px(86), Px(32));
            dialog.Controls.AddRange(new Control[] { label, name, hint, effects, cancel, save });

            bool changed = false;
            Action validate = delegate {
                string value = name.Text.Trim();
                bool unique = !book.Presets.Any(p => p != previous && String.Equals(value, p.Name, StringComparison.OrdinalIgnoreCase));
                bool valid = unique && LootPreset.ValidName(value);
                hint.ForeColor = value.Length == 0 || valid ? LootTheme.Muted : LootTheme.Rose;
                hint.Text = value.Length == 0 || valid ? info : "Choose a different preset name.";
                bool renamed = editing && value != previous.Name;
                save.Text = !editing ? "Save" : renamed && !changed ? "Rename" : "Save changes";
                save.Enabled = valid && (!editing || changed || renamed);
            };
            name.TextChanged += delegate { validate(); };
            validate();
            Action<LootPreset> commit = next => {
                if (CommitPreset(previous, next)) dialog.DialogResult = DialogResult.OK;
                else
                {
                    hint.ForeColor = LootTheme.Rose;
                    hint.Text = "Couldn't save. Check the editor message and try again.";
                }
            };

            if (editing)
            {
                var editor = inspector.CreatePresetEditor(previous);
                editor.SetBounds(Px(16), Px(140), Px(420), Px(height - 198));
                var replace = LootTheme.Button("Use item style");
                replace.SetBounds(Px(302), Px(106), Px(134), Px(27));
                var remove = LootTheme.Button("Delete");
                remove.ForeColor = LootTheme.Rose;
                remove.SetBounds(Px(16), Px(height - 49), Px(80), Px(32));
                dialog.Controls.AddRange(new Control[] { editor, replace, remove });
                editor.ApplyEdit += change => { changed = true; validate(); };
                effects.CheckedChanged += delegate {
                    editor.LoadStyle(editor.CurrentStyle, effects.Checked);
                    changed = true;
                    validate();
                };
                replace.Click += delegate {
                    editor.LoadStyle(current, effects.Checked);
                    changed = true;
                    validate();
                };
                remove.Click += delegate {
                    string question = "Delete “" + previous.Name + "” from all profiles?";
                    if (linked > 0) question += "\n\n" + count + (linked == 1 ?
                        " will keep its current style and sound." : " will keep their current styles and sounds.");
                    if (MessageBox.Show(dialog, question, "Delete preset", MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                        commit(null);
                };
                save.Click += delegate {
                    editor.ValidateChildren(ValidationConstraints.Visible | ValidationConstraints.Enabled);
                    commit(LootPreset.Capture(name.Text, editor.CurrentStyle, effects.Checked));
                };
            }
            else
            {
                var sample = LootTheme.Label("Label preview", 10, true);
                sample.AutoSize = false;
                sample.TextAlign = ContentAlignment.MiddleCenter;
                sample.AutoEllipsis = true;
                sample.SetBounds(Px(16), Px(109), Px(420), Px(41));
                sample.BackColor = ColorTranslator.FromHtml(current.BackgroundColor);
                sample.ForeColor = ColorTranslator.FromHtml(current.TextColor);
                sample.Paint += delegate(object sender, PaintEventArgs e) {
                    ControlPaint.DrawBorder(e.Graphics, sample.ClientRectangle,
                        ColorTranslator.FromHtml(current.BorderColor), ButtonBorderStyle.Solid);
                };
                name.TextChanged += delegate { sample.Text = String.IsNullOrWhiteSpace(name.Text) ? "Label preview" : name.Text.Trim(); };
                dialog.Controls.Add(sample);
                save.Click += delegate { commit(LootPreset.Capture(name.Text, current, effects.Checked)); };
            }
            dialog.AcceptButton = save;
            dialog.ActiveControl = name;
            name.SelectAll();
            return dialog.ShowDialog(owner) == DialogResult.OK;
        }
    }
}
