using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class LootEditor
{
    private const string ProfileFileFilter = "Poe2 Overlay profile (*.poe2profile)|*.poe2profile";

    private void ExportProfile()
    {
        if (!SaveDraft()) return;
        using (var picker = new SaveFileDialog {
            Title = "Export profile with base filter, rules, all presets and sounds",
            RestoreDirectory = true, Filter = ProfileFileFilter, DefaultExt = "poe2profile", OverwritePrompt = true,
            FileName = "Poe2 " + String.Concat(Profile.Name.Select(c =>
                Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) + ".poe2profile" })
        {
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                LootProfileFile.Save(picker.FileName, book, store);
                Report("Share just " + Path.GetFileName(picker.FileName) + ". Rules, base, presets and sounds included.");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Cannot export profile", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    private void ImportProfile()
    {
        if (reloading || !SaveDraft()) return;
        using (var picker = new OpenFileDialog {
            Title = "Import a complete loot profile", RestoreDirectory = true, Filter = ProfileFileFilter,
            CheckFileExists = true, Multiselect = false })
        {
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                ReviewAndApplyProfile(LootProfileFile.Load(picker.FileName));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Cannot import profile", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    internal void ReviewAndApplyProfile(LootProfileFile file)
    {
        DialogResult choice;
        using (var review = ReviewProfile(file)) choice = review.ShowDialog(this);
        if (choice == DialogResult.OK || choice == DialogResult.Yes)
            ApplySharedProfile(file, choice == DialogResult.Yes);
    }

    private Form ReviewProfile(LootProfileFile file)
    {
        var dialog = PresetWindow("Import profile", 468, 304);
        var active = LootSelection.Read(store);
        bool offerReload = canReload && active.CanReload;
        var name = LootTheme.Label(file.LocalName(book), 12, true);
        name.AutoSize = false;
        name.AutoEllipsis = true;
        name.SetBounds(Px(16), Px(53), Px(436), Px(29));
        name.ForeColor = LootTheme.Mint;
        var summary = LootTheme.Label(String.Format("{0:N0} rules   ·   {1} presets   ·   {2} custom sounds",
            file.RuleCount, file.PresetCount, file.SoundCount), 10, true);
        summary.Location = new Point(Px(16), Px(86));
        var note = LootTheme.Label((file.Standalone ? "Standalone filter. " : "Local copy of the base filter. ") +
            "Identical presets stay linked across profiles.\n" +
            (file.UpgradedLevels > 0 ? file.UpgradedLevels + " T1 rules updated to ilvl 81.\n" : "\n") +
            "Adds a new editable profile and writes Poe2 Overlay.filter. Existing filter files are backed up automatically.");
        note.AutoSize = false;
        note.SetBounds(Px(16), Px(118), Px(436), Px(85));
        var hint = LootTheme.Label(offerReload ? "Close chat first. Reload sends /reloaditemfilter once." :
            active.CanReload ? "Refresh the item filter in PoE2 after importing." :
            "Then select Poe2 Overlay in PoE2 under Options → Game → Item Filter.");
        hint.ForeColor = LootTheme.Gold;
        hint.AutoSize = false;
        hint.SetBounds(Px(16), Px(207), Px(436), Px(40));
        var cancel = LootTheme.Button("Cancel");
        cancel.DialogResult = DialogResult.Cancel;
        cancel.SetBounds(Px(16), Px(252), Px(85), Px(36));
        var publish = LootTheme.Button("Import & apply");
        publish.DialogResult = DialogResult.OK;
        publish.SetBounds(Px(offerReload ? 156 : 308), Px(252), Px(144), Px(36));
        dialog.Controls.AddRange(new Control[] { name, summary, note, hint, cancel, publish });
        if (offerReload)
        {
            var send = LootTheme.Button("Import & reload");
            send.DialogResult = DialogResult.Yes;
            send.SetBounds(Px(308), Px(252), Px(144), Px(36));
            LootTheme.Emphasize(send, LootTheme.Mint);
            dialog.Controls.Add(send);
        }
        else LootTheme.Emphasize(publish, LootTheme.Mint);
        dialog.ActiveControl = cancel;
        return dialog;
    }

    // The review authorizes a new local output, preserving any copied files.
    // Publish inside the import transaction so failures roll back its assets.
    private void ApplySharedProfile(LootProfileFile file, bool sendCommand)
    {
        book = file.Import(book, store, staged => library.Apply(staged, message => true, book));
        history.Clear();
        future.Clear();
        draft.Stop();
        unsaved = false;
        reloadProblem = null;
        presetTab = 2;
        Populate(false);
        if (Profile.Rules.Count > 0) browser.ShowRules();
        Report("Imported and applied “" + Profile.Name + "”. Edit items under My rules.");
        if (!sendCommand) return;
        if (reload.Enabled) ExitEditor(true);
        else Report("Imported and applied. Refresh Poe2 Overlay in PoE2 to load the changes.", true);
    }
}
