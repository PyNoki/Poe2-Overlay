using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class LootEditor
{
    private void SelectProfile(int index)
    {
        history.Clear();
        future.Clear();
        book.Selected = index;
        MarkDraft();
        Populate(false);
    }

    private void ShowProfileMenu()
    {
        var menu = new ContextMenuStrip { Font = Font };
        DeskTheme.Menu(menu);
        menu.Items.Add("Export profile…", null, delegate { ExportProfile(); });
        menu.Items.Add("Import profile…", null, delegate { ImportProfile(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("New profile…", null, delegate { NameProfile(false, false); });
        menu.Items.Add("Duplicate profile…", null, delegate { NameProfile(true, false); });
        menu.Items.Add("Rename profile…", null, delegate { NameProfile(false, true); });
        menu.Items.Add("Remove profile…", null, delegate {
            if (MessageBox.Show(this, "Remove “" + Profile.Name + "” and its rules from the editor? Your applied filter stays in place.",
                "Remove profile", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            book.Profiles.RemoveAt(book.Selected);
            SelectProfile(0);
        }).Enabled = book.Profiles.Count > 1;
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Edit linked rules…", null, delegate { EditLinkedRules(this); }).Enabled = HasLinkedRules;
        menu.Items.Add("Export presets…", null, delegate { ExportPresets(this); }).Enabled = book.Presets.Count > 0;
        menu.Items.Add("Load presets…", null, delegate { LoadPresets(this); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("View generated filter…", null, delegate { ViewFilter(); });
        menu.Items.Add("Open filter folder", null, delegate { OpenFilterFolder(); }).Enabled = Directory.Exists(store.Root);
        menu.Closed += delegate { BeginInvoke((Action)menu.Dispose); };
        menu.Show(manage, new Point(0, manage.Height));
    }

    private void NameProfile(bool copy, bool rename)
    {
        using (var dialog = new Form { Text = rename ? "Rename profile" : copy ? "Duplicate profile" : "New profile",
            Font = Font, BackColor = LootTheme.Panel, ForeColor = LootTheme.Text, StartPosition = FormStartPosition.CenterParent,
            ShowInTaskbar = false, MinimizeBox = false, MaximizeBox = false, FormBorderStyle = FormBorderStyle.FixedDialog,
            AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(Px(380), Px(148)) })
        {
            var name = new TextBox { Text = rename ? Profile.Name : copy ? Profile.Name + " copy" : "", MaxLength = 48,
                BackColor = LootTheme.Raised, ForeColor = LootTheme.Text, BorderStyle = BorderStyle.FixedSingle };
            var label = LootTheme.Label("Profile name", 10, true);
            label.Location = new Point(Px(16), Px(13));
            name.SetBounds(Px(16), Px(41), Px(348), name.PreferredHeight);
            var hint = LootTheme.Label("");
            hint.Location = new Point(Px(16), Px(71));
            hint.ForeColor = LootTheme.Muted;
            var yes = LootTheme.Button(rename ? "Rename" : "Create", true);
            yes.SetBounds(Px(272), Px(102), Px(92), Px(31));
            yes.DialogResult = DialogResult.OK;
            var no = LootTheme.Button("Cancel");
            no.SetBounds(Px(176), Px(102), Px(86), Px(31));
            no.DialogResult = DialogResult.Cancel;
            Action validate = delegate {
                string value = name.Text.Trim();
                bool unique = !book.Profiles.Any(p => (!rename || p != Profile) && p.Name.Equals(value, StringComparison.OrdinalIgnoreCase));
                yes.Enabled = unique && value.Length != 0 && !value.Any(Char.IsControl);
                hint.Text = !unique ? "Choose a different name." :
                    rename ? "Keep the same rules." : copy ? "Copy this base and all overrides." : "Use this base with no overrides.";
            };
            name.TextChanged += delegate { validate(); };
            validate();
            dialog.Controls.AddRange(new Control[] { name, label, hint, yes, no });
            dialog.AcceptButton = yes;
            dialog.CancelButton = no;
            DeskTheme.Dark(dialog);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (rename)
            {
                Profile.Name = name.Text.Trim();
                SelectProfile(book.Selected);
            }
            else
            {
                var next = copy ? Profile.Copy() : new LootProfile { Source = Profile.Source };
                next.Name = name.Text.Trim();
                book.Profiles.Add(next);
                SelectProfile(book.Profiles.Count - 1);
            }
        }
    }

    private void ViewFilter()
    {
        try
        {
            string source = FilterStore.ReadSource(sources.SelectedItem as FilterSource);
            string text = LootRules.Generate(FilterCatalog.Editor(source), Profile.Rules, source);
            using (var window = new Form { Text = "Preview  ·  " + FilterStore.FileName, StartPosition = FormStartPosition.CenterParent,
                Size = new Size(Math.Min(Width, Px(795)), Height - Px(65)), ShowInTaskbar = false, MinimizeBox = false })
            {
                var code = new TextBox { BackColor = LootTheme.Bg, ForeColor = LootTheme.Mint, Font = new Font("Consolas", 10),
                    Multiline = true, WordWrap = false, Dock = DockStyle.Fill, ReadOnly = true, ScrollBars = ScrollBars.Both,
                    Text = text.Replace("\r\n", "\n").Replace("\n", "\r\n") };
                DeskTheme.Dark(window);
                DeskTheme.Dark(code);
                window.Controls.Add(code);
                window.Shown += delegate { code.Select(0, 0); };
                window.ShowDialog(this);
            }
        }
        catch (Exception ex) { Report(ex.Message, true); }
    }
}
