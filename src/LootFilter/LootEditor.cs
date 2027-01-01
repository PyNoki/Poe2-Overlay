using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Drafts and history stay separate from the one filter file that PoE2 reads.
// Only Apply (or the explicit Apply & reload click) publishes anything.
internal sealed partial class LootEditor : Form
{
    private readonly FilterStore store;
    private readonly LootLibrary library;
    private LootBook book;
    private readonly Func<string, bool> confirmApply;
    private LootProfile Profile { get { return book.Profiles[book.Selected]; } }
    private readonly List<LootProfile> history = new List<LootProfile>();
    private readonly Stack<LootProfile> future = new Stack<LootProfile>();
    private readonly Timer draft = new Timer { Interval = 500 };
    private readonly LootBrowser browser = new LootBrowser();
    private readonly LootInspector inspector;
    private readonly ToolTip tips = new ToolTip { AutoPopDelay = 15000 };
    private readonly Label title = LootTheme.Label("Loot filter", 18, true);
    private readonly Label totals = LootTheme.Label("", 9, true);
    private readonly Button undo = LootTheme.Button("Undo", glyph: "\uE7A7"), redo = LootTheme.Button("Redo", glyph: "\uE7A6");
    private readonly Button pick = LootTheme.Button("Pick loot", glyph: "\uE81D");
    private readonly Button close = LootTheme.Button("Esc    ×");
    private readonly Label profileLabel = LootTheme.Label("Profile", 9, true), sourceLabel = LootTheme.Label("Base filter", 9, true);
    private readonly ComboBox profiles = LootTheme.Picker(), sources = LootTheme.Picker();
    private readonly Button manage = LootTheme.Button("Manage…");
    private readonly Button refresh = LootTheme.Button("Refresh");
    private readonly LinkLabel destination = new LinkLabel {
        Name = "LootDestination", Text = "Saves to " + FilterStore.FileName, UseMnemonic = false,
        LinkArea = new LinkArea("Saves to ".Length, FilterStore.FileName.Length), TextAlign = ContentAlignment.MiddleLeft,
        LinkColor = LootTheme.Accent, ActiveLinkColor = LootTheme.Mint, VisitedLinkColor = LootTheme.Accent
    };
    private readonly Label gameFilter = LootTheme.Label("", 9, true);
    private readonly Label status = LootTheme.Label("");
    private readonly Label guidance = LootTheme.Label("");
    private readonly Button apply = LootTheme.Button("Apply", true, "\uE73E"), reload = LootTheme.Button("Apply & reload");
    private FilterEntry[] entries;
    private Dictionary<string, LootRule> samples;
    private LootSelection selection;
    private bool syncing, unsaved, canReload, reloading;
    private string reloadProblem;
    private float scale = 1;
    private Point? drag;
    internal event Action<bool> LeaveEditor;
    internal event Action PickRequested;
    internal FilterEntry[] Catalog { get { return entries; } }

    internal LootEditor(FilterStore store, Func<string, bool> confirmApply = null)
    {
        this.store = store;
        this.confirmApply = confirmApply ?? (message => MessageBox.Show(this, message,
            "Keep existing files and apply?", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) == DialogResult.OK);
        library = new LootLibrary(store);
        book = library.Load();
        inspector = new LootInspector(store.Root);
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9f);
        Text = "Loot filter  ·  " + AppInfo.Name;
        BackColor = LootTheme.Bg;
        ForeColor = LootTheme.Text;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        DeskTheme.Dark(this);
        ClientSize = new Size(1000, 740);
        Controls.AddRange(new Control[] { title, totals, pick, undo, redo, close, profileLabel, profiles, manage, sourceLabel,
            sources, refresh, browser, inspector, destination, gameFilter, status, guidance, apply, reload });
        foreach (Label label in new[] { title, totals, profileLabel, sourceLabel, gameFilter, status, guidance })
        {
            label.AutoSize = false;
            label.AutoEllipsis = true;
            label.TextAlign = ContentAlignment.MiddleLeft;
        }
        totals.ForeColor = LootTheme.Accent;
        destination.ForeColor = sourceLabel.ForeColor = profileLabel.ForeColor = LootTheme.Muted;
        gameFilter.Name = "GameFilter";
        guidance.Name = "LootGuidance";
        destination.LinkClicked += delegate { OpenFilterFolder(); };
        tips.SetToolTip(destination, store.Output + Environment.NewLine + "Open the filter folder.");
        profiles.Name = "Profiles";
        sources.Name = "BaseFilter";
        profiles.AccessibleName = "Loot profile";
        sources.AccessibleName = "Base loot filter";
        apply.Name = "ApplyLoot";
        reload.Name = "ReloadLoot";
        pick.Name = "PickLoot";
        pick.ForeColor = LootTheme.Accent;
        tips.SetToolTip(pick, "Choose a visible drop from PoE2. Available when opened from the game wheel.");
        pick.Click += delegate { if (PickRequested != null && SaveDraft()) PickRequested(); };
        tips.SetToolTip(apply, "Write Poe2 Overlay.filter and keep the editor open. Ctrl+S");
        tips.SetToolTip(refresh, "Check the available filters and the filter selected in PoE2.");
        tips.SetToolTip(close, "Save your draft and close. Does not apply changes.");
        tips.SetToolTip(undo, "Undo the last edit in this profile (Ctrl+Z).");
        tips.SetToolTip(redo, "Redo an edit (Ctrl+Y).");
        title.Cursor = Cursors.SizeAll;
        foreach (Control c in new Control[] { this, title, totals })
        {
            c.MouseDown += delegate(object sender, MouseEventArgs e) {
                if (e.Button == MouseButtons.Left) drag = PointToClient(Cursor.Position);
            };
            c.MouseMove += delegate(object sender, MouseEventArgs e) {
                if (e.Button != MouseButtons.Left) drag = null;
                if (!drag.HasValue) return;
                var area = Screen.FromPoint(Cursor.Position).WorkingArea;
                Location = new Point(Math.Max(area.Left, Math.Min(area.Right - Width, Cursor.Position.X - drag.Value.X)),
                    Math.Max(area.Top, Math.Min(area.Bottom - Height, Cursor.Position.Y - drag.Value.Y)));
            };
            c.MouseUp += delegate { drag = null; };
        }
        browser.SelectionChanged += Inspect;
        browser.Choose += Choose;
        browser.PasteRequested += delegate { PasteItem(false); };
        inspector.ApplyEdit += change => Edit(change);
        inspector.BrowseRequested += BrowsePresets;
        inspector.SavePresetRequested += delegate { ManagePreset(this, null); };
        inspector.PresetName = id => book.Presets.Where(p => p.Id == id).Select(p => p.Name).FirstOrDefault();
        inspector.EditPresetRequested += id => {
            var preset = book.Presets.FirstOrDefault(p => p.Id == id);
            if (preset != null) ManagePreset(this, preset);
        };
        inspector.TierChanged += cutoff => {
            Edit(r => r.SetCommonTier(cutoff), cutoff != 0);
            Inspect();
        };
        draft.Tick += delegate { SaveDraft(false); };
        close.Click += delegate { ExitEditor(false); };
        undo.Click += delegate { Navigate(false); };
        redo.Click += delegate { Navigate(true); };
        apply.Click += delegate { Publish(false); };
        reload.Click += delegate { Publish(true); };
        manage.Click += delegate { ShowProfileMenu(); };
        refresh.Click += delegate { Populate(true); };
        profiles.SelectedIndexChanged += delegate {
            if (!syncing && profiles.SelectedIndex >= 0 && book.Selected != profiles.SelectedIndex)
                SelectProfile(profiles.SelectedIndex);
        };
        sources.SelectedIndexChanged += delegate {
            var source = sources.SelectedItem as FilterSource;
            if (syncing || source == null || source.Id == Profile.Source) return;
            Remember();
            Profile.Source = source.Id;
            MarkDraft();
            Populate(true);
        };
        Resize += delegate { Arrange(); };
        Arrange();
        UpgradeLevels();
    }

    private void UpgradeLevels()
    {
        int[] counts;
        try
        {
            var updated = LootLevelUpgrade.Upgrade(book, library.Save, out counts);
            if (counts[book.Selected] > 0) Remember();
            book = updated;
        }
        catch (Exception ex)
        {
            Populate(false);
            Report("Could not update T1 levels. " + ex.Message, true);
            return;
        }
        Populate(false);
        if (counts[book.Selected] > 0)
            Report("Updated " + counts[book.Selected] + " T1 rules to ilvl 81. Apply to use them, or Undo to revert.");
        else if (counts.Sum() > 0)
            Report("Updated T1 rules to ilvl 81 in other profiles. Select a profile and apply to use it.");
    }

    internal void Open(Rectangle work, bool inGame, bool allowReload)
    {
        canReload = allowReload;
        pick.Enabled = inGame;
        TopMost = inGame;
        if (!Visible)
        {
            using (var g = CreateGraphics()) scale = g.DpiX / 96f;
            int width = Math.Min(Px(1020), work.Width - Px(16));
            int height = Math.Min(Px(740), work.Height - Px(16));
            // On a small desktop, provide access to both panes without clipping.
            AutoScroll = width < Px(850) || height < Px(536);
            AutoScrollMinSize = AutoScroll ? new Size(Px(850), Px(536)) : Size.Empty;
            Bounds = new Rectangle(work.X + (work.Width - width) / 2, work.Y + (work.Height - height) / 2, width, height);
            Arrange();
            Show();
            browser.RevealSelection();
        }
        UpdateActions(true);
        Activate();
    }

    internal void ShowPicked(FilterEntry entry, IEnumerable<FilterEntry> drops)
    {
        browser.ShowPicked(entry, drops);
        Report(entry.Category == "Tablets" ? "Picked " + entry.Name + ". Switch to Uniques to edit unique drops on this base." :
            entry.Variant == LootVariant.Unknown ? "Picked " + entry.Name + ". Choose Show, Hide, Use base or a preset." :
            "Picked " + (entry.Variant == LootVariant.Plain ? "plain " : "") + entry.DropName +
            ". Choose variants below the preview. They share one style.");
    }

    private int Px(int value) { return (int)Math.Round(value * scale); }
    private void Arrange()
    {
        if (inspector == null) return;
        int w = Math.Max(ClientSize.Width, AutoScrollMinSize.Width), h = Math.Max(ClientSize.Height, AutoScrollMinSize.Height);
        int pad = Px(16), gap = Px(8), right = w - pad;
        int divider = right - Px(w < Px(940) ? 370 : 416);
        SuspendLayout();
        title.SetBounds(pad + Px(40), Px(4), Px(136), Px(46));
        totals.SetBounds(title.Right + Px(12), Px(6), w - Px(558), Px(42));
        close.SetBounds(right - Px(76), Px(12), Px(76), Px(30));
        redo.SetBounds(close.Left - Px(85), Px(12), Px(66), Px(30));
        undo.SetBounds(redo.Left - Px(70), Px(12), Px(66), Px(30));
        pick.SetBounds(undo.Left - Px(112), Px(12), Px(96), Px(30));
        profileLabel.SetBounds(pad, Px(56), Px(54), Px(29));
        profiles.SetBounds(profileLabel.Right, Px(59), w / 4 - Px(30), profiles.PreferredHeight);
        profiles.DropDownWidth = Math.Max(profiles.Width, Px(275));
        manage.SetBounds(profiles.Right + gap, Px(56), Px(84), Px(29));
        sourceLabel.SetBounds(manage.Right + Px(24), Px(56), Px(84), Px(29));
        refresh.SetBounds(right - Px(76), Px(56), Px(76), Px(29));
        sources.SetBounds(sourceLabel.Right, Px(59), refresh.Left - gap - sourceLabel.Right, sources.PreferredHeight);
        sources.DropDownWidth = Math.Max(sources.Width, Px(355));
        int bodyTop = Px(100), footer = h - Px(75);
        browser.SetBounds(pad, bodyTop, divider - Px(12) - pad, footer - bodyTop);
        browser.SetScale(scale);
        inspector.SetBounds(divider, bodyTop, right - divider, footer - bodyTop);
        reload.SetBounds(right - Px(143), footer + Px(17), Px(143), Px(40));
        apply.SetBounds(reload.Left - gap - Px(94), reload.Top, Px(94), reload.Height);
        destination.SetBounds(pad, footer + Px(6), destination.PreferredWidth + Px(4), Px(21));
        gameFilter.SetBounds(destination.Right, destination.Top, apply.Left - pad - destination.Right, destination.Height);
        status.SetBounds(pad, footer + Px(27), apply.Left - Px(32), Px(21));
        guidance.SetBounds(pad, footer + Px(48), status.Width, Px(21));
        ResumeLayout();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        ControlPaint.DrawBorder(g, ClientRectangle, LootTheme.Edge, ButtonBorderStyle.Solid);
        using (var line = new Pen(LootTheme.Edge))
            g.DrawLine(line, title.Right, title.Top + Px(13), title.Right, title.Bottom - Px(13));
        if (Icon != null) g.DrawIcon(Icon, new Rectangle(title.Left - Px(38), title.Top + Px(8), Px(30), Px(30)));
        int inset = Px(3);
        DeskTheme.Box(g, Rectangle.Inflate(browser.Bounds, inset, inset), Px(9), LootTheme.Panel, LootTheme.Edge);
        DeskTheme.Box(g, Rectangle.Inflate(inspector.Bounds, inset, inset), Px(9), LootTheme.Panel, LootTheme.Edge);
    }

    private void OpenFilterFolder()
    {
        if (!Directory.Exists(store.Root)) { Report("Open PoE2 once to create the filter folder.", true); return; }
        try { Process.Start(new ProcessStartInfo(store.Root) { UseShellExecute = true }); }
        catch (Exception ex) { Report(ex.Message, true); }
    }

    private bool Published { get { return !String.IsNullOrEmpty(book.OutputHash) && File.Exists(store.Output); } }

    // Recheck the actual game setting before each stage of the one-click
    // command, including the final Enter. The chosen base is independent.
    internal bool CanReloadSelection()
    {
        return canReload && Published && LootSelection.Read(store).CanReload;
    }

    internal void SetReloading(bool busy, string problem = null)
    {
        reloading = busy;
        reloadProblem = problem;
        reload.Text = busy ? "Reloading…" : "Apply & reload";
        apply.Enabled = !busy;
        UpdateActions(!busy);
    }

    private void UpdateActions(bool refreshSelection = false)
    {
        undo.Enabled = history.Count > 0;
        redo.Enabled = future.Count > 0;
        int hidden = Profile.Rules.Values.Count(r => r.Hidden);
        totals.Text = (Profile.Rules.Count - hidden) + " shown   ·   " + hidden + " hidden";
        bool published = Published;
        if (refreshSelection || selection == null)
        {
            selection = LootSelection.Read(store);
            gameFilter.Text = "·    PoE2 filter    " + selection.DisplayName +
                (selection.LoadFailed ? "   ·   Load failed" : selection.Known && !selection.IsOutputSelected ? "   ·   Different filter" : "");
            gameFilter.ForeColor = selection.CanReload ? LootTheme.Mint : LootTheme.Gold;
            tips.SetToolTip(gameFilter, gameFilter.Text);
        }
        reload.Enabled = !reloading && canReload && published && selection.CanReload;
        string note = !published ? "Click Apply, then select Poe2 Overlay under Options → Game → Item Filter." :
            !selection.CanReload ? "Refresh Options → Game → Item Filter, select Poe2 Overlay, then click Refresh here." :
            !canReload ? "Refresh in PoE2 after applying. Open from the wheel for one-click reload." :
            reloading ? "Returning to PoE2. Keep chat closed and release held keys." :
            reloadProblem ?? "Close chat first. Reload uses the clipboard and sends /reloaditemfilter once.";
        guidance.ForeColor = selection.CanReload && reloadProblem == null ? LootTheme.Muted : LootTheme.Gold;
        guidance.Text = note;
        tips.SetToolTip(guidance, note);
        tips.SetToolTip(reload, note);
    }

    private void Report(string message, bool warning = false)
    {
        status.Text = message;
        status.ForeColor = warning ? LootTheme.Gold : LootTheme.Text;
        tips.SetToolTip(status, message);
    }

    private void Populate(bool keep)
    {
        syncing = true;
        try
        {
            profiles.Items.Clear();
            foreach (var profile in book.Profiles) profiles.Items.Add(profile.Name);
            profiles.SelectedIndex = book.Selected;
            sources.Items.Clear();
            var available = store.Sources();
            sources.Items.AddRange(available);
            var selected = available.FirstOrDefault(s => s.Id.Equals(Profile.Source, StringComparison.OrdinalIgnoreCase));
            if (selected == null)
            {
                selected = new FilterSource { Id = Profile.Source, Name = "Unavailable · choose a base" };
                sources.Items.Add(selected);
            }
            sources.SelectedItem = selected;
            tips.SetToolTip(sources, selected.Name + ". Apply copies this filter after your rules.");
            string original = FilterStore.ReadSource(selected);
            entries = FilterCatalog.Editor(original);
            samples = LootSamples.Read(original, entries);
            Report("Select items with Ctrl or Shift. Choose Use base to remove overrides.");
        }
        catch (Exception ex)
        {
            entries = FilterCatalog.Editor(null);
            samples = new Dictionary<string, LootRule>();
            Report(ex.Message, true);
        }
        finally { syncing = false; }
        inspector.SetCurrencyPresets(samples);
        browser.Populate(Profile, entries, keep);
        UpdateActions(true);
    }

    private void Inspect()
    {
        var selection = browser.Selection;
        var first = selection.FirstOrDefault();
        LootRule rule = null;
        LootRule other = null;
        if (selection.Length == 1 && (first.SupportsUnique || first.Regular != null))
            Profile.Rules.TryGetValue(first.SupportsUnique ? first.UniqueKey : first.Regular.Key, out other);
        inspector.OtherRarityRule = other;
        if (first != null && selection.Any(e => e.Conditions == ""))
        {
            inspector.Inspect(null, null, 0);
            Report("Unavailable in this base. Select Use base to remove the override.", true);
            return;
        }
        bool inherited = first != null && !Profile.Rules.TryGetValue(first.Key, out rule) &&
            samples.TryGetValue(first.Key, out rule);
        if (selection.Length > 1)
        {
            // Don't offer gear or stack conditions for unrelated item types.
            first = new FilterEntry { Name = first.Name, Category = first.Category,
                Key = selection.All(e => e.UniqueOnly) ? first.Key : "",
                Gear = selection.All(e => e.Gear), Stackable = selection.All(e => e.Stackable) };
            if (rule != null && rule.MinStack > 5000) { rule = rule.Copy(); rule.MinStack = 5000; }
        }
        inspector.Inspect(first, rule, selection.Length, inherited);
        CheckMixedProtection(selection);
    }

    private void CheckMixedProtection(FilterEntry[] selected)
    {
        if (selected.Length < 2 || !selected.All(item => item.Gear)) return;
        int unprotected = selected.Count(item => {
            LootRule rule;
            return Profile.Rules.TryGetValue(item.Key, out rule) && !rule.ProtectUniques;
        });
        if (unprotected > 0 && unprotected < selected.Length) inspector.MarkMixedProtection();
    }

    private void Choose(LootBrowser.Choice choice)
    {
        if (choice == LootBrowser.Choice.Inherit) Edit(null);
        else Edit(r => r.Hidden = choice == LootBrowser.Choice.Hide);
        Inspect();
    }

    private void Edit(Action<LootRule> change, bool hideNew = false)
    {
        var selected = browser.Selection;
        if (selected.Length == 0 || change != null && selected.Any(e => e.Conditions == "")) return;
        Remember();
        bool detached = false;
        foreach (var item in selected)
        {
            if (change == null) Profile.Rules.Remove(item.Key);
            else
            {
                LootRule rule;
                if (!Profile.Rules.TryGetValue(item.Key, out rule))
                {
                    rule = samples.TryGetValue(item.Key, out rule) ? rule.Copy() : new LootRule();
                    // A new Hide below rule leaves higher tiers to the base.
                    // Preserve a prior explicit Show style if there is one.
                    rule.Hidden = hideNew;
                }
                change(rule);
                // A local style edit is a deliberate override. Changes to
                // conditions and fields outside a label preset stay linked.
                if (!String.IsNullOrEmpty(rule.PresetId) &&
                    !book.Presets.Any(p => p.Id == rule.PresetId && p.Matches(rule)))
                {
                    rule.PresetId = "";
                    detached = true;
                }
                Profile.Rules[item.Key] = rule;
            }
        }
        browser.RefreshRows(change == null);
        CheckMixedProtection(selected);
        MarkDraft();
        if (detached)
        {
            Inspect();
            Report("Edited this selection only. Reapply a saved preset to link it again.");
        }
    }

    private int LinkedCount(LootPreset preset)
    {
        return book.Profiles.Sum(p => p.Rules.Values.Count(r => r.PresetId == preset.Id));
    }

    private bool CommitPreset(LootPreset previous, LootPreset next)
    {
        LootBook candidate;
        bool linked = false;
        try
        {
            candidate = book.WithPreset(previous, next);
            if (previous == null)
            {
                foreach (var entry in browser.Selection)
                {
                    LootRule rule;
                    if (!candidate.Profiles[book.Selected].Rules.TryGetValue(entry.Key, out rule) ||
                        !next.Matches(rule)) continue;
                    next.ApplyTo(rule);
                    linked = true;
                }
            }
            library.Save(candidate);
        }
        catch (Exception ex)
        {
            Report("Preset change failed. " + ex.Message, true);
            return false;
        }
        AcceptPresets(candidate, linked);
        Report(next == null ? "Preset deleted. Items keep their last style." :
            "Saved “" + next.Name + "” · " + LinkedCount(next) + " linked. Apply to update the game filter.");
        return true;
    }

    private void AcceptPresets(LootBook candidate, bool linked)
    {
        draft.Stop();
        unsaved = false;
        if (linked) Remember();
        book.Presets = candidate.Presets;
        for (int i = 0; i < book.Profiles.Count; i++)
            book.Profiles[i].Rules = candidate.Profiles[i].Rules;
        // Undo is local to one profile. A shared preset edit or deletion
        // must also survive undoing or redoing an unrelated item change.
        book.ResolveLinks(history.Concat(future));
        presetTab = 2;
        browser.RefreshRows(false);
        Inspect();
        UpdateActions();
    }

    private void Remember()
    {
        if (history.Count == 40) history.RemoveAt(0);
        history.Add(Profile.Copy());
        future.Clear();
    }

    private void Navigate(bool forward)
    {
        if (forward ? future.Count == 0 : history.Count == 0) return;
        if (forward)
        {
            history.Add(Profile);
            book.Profiles[book.Selected] = future.Pop();
        }
        else
        {
            future.Push(Profile);
            book.Profiles[book.Selected] = history[history.Count - 1];
            history.RemoveAt(history.Count - 1);
        }
        Populate(true);
        MarkDraft();
    }

    private void MarkDraft()
    {
        reloadProblem = null;
        unsaved = true;
        draft.Stop();
        draft.Start();
        UpdateActions();
        Report("Draft changed. Apply to update Poe2 Overlay.filter.");
    }

    internal bool SaveDraft(bool commitInput = true)
    {
        // A typed quantity may still be in a spinner's text box on Esc or
        // focus loss. Leave it alone while the player is still typing.
        if (commitInput) inspector.ValidateChildren(ValidationConstraints.Visible | ValidationConstraints.Enabled);
        draft.Stop();
        if (!unsaved) return true;
        try
        {
            library.Save(book);
            unsaved = false;
            Report("Draft saved locally. Apply to update Poe2 Overlay.filter.");
            return true;
        }
        catch (Exception ex) { Report("Draft not saved. " + ex.Message, true); return false; }
    }

    private void Publish(bool sendCommand)
    {
        if (reloading || sendCommand && !reload.Enabled) return;
        inspector.ValidateChildren(ValidationConstraints.Visible | ValidationConstraints.Enabled);
        draft.Stop();
        try
        {
            bool changed = library.Apply(book, confirmApply);
            unsaved = false;
            reloadProblem = null;
            UpdateActions(true);
            if (sendCommand && !reload.Enabled)
            {
                Report("Saved Poe2 Overlay.filter. Reload stopped because the game selection could not be verified.", true);
                return;
            }
            Report(changed ? "Applied to Poe2 Overlay.filter. Your base file is unchanged." :
                "Poe2 Overlay.filter already matches this profile.");
        }
        catch (Exception ex)
        {
            UpdateActions(true);
            Report(ex.Message, true);
            if (unsaved)
            {
                try { library.Save(book); unsaved = false; }
                catch (Exception saveError) { Report("Draft not saved. " + saveError.Message, true); }
            }
            return;
        }
        if (sendCommand) ExitEditor(true);
    }

    private void ExitEditor(bool sendCommand)
    {
        if (!SaveDraft() && (sendCommand || MessageBox.Show(this,
            "Your draft could not be saved. Close the editor and keep the changes in memory until the app exits?",
            "Loot filter", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes))
            return;
        if (LeaveEditor != null) LeaveEditor(sendCommand);
        else Hide();
    }

    private bool PasteItem(bool allowPlain)
    {
        string raw;
        try { raw = Clipboard.GetText(); }
        catch (ExternalException) { Report("Clipboard busy. Try again.", true); return true; }
        string item = LootGear.PastedName(raw, entries);
        if (item == null)
        {
            if (allowPlain) return false;
            Report("Copy an item in PoE2 with Ctrl+C first.", true);
            return true;
        }
        browser.Locate(item);
        Report("Looking up " + item + ". Select Show, Hide or Use base.");
        return true;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && !profiles.DroppedDown && !sources.DroppedDown && !browser.Picking && !inspector.Picking)
        {
            ExitEditor(false);
            return true;
        }
        if (keyData == (Keys.Control | Keys.F)) { browser.Find(); return true; }
        if (keyData == (Keys.Control | Keys.S)) { Publish(false); return true; }
        if (keyData == (Keys.Control | Keys.V)) return PasteItem(browser.Typing || inspector.ContainsFocus);
        if (!browser.Typing)
        {
            if (keyData == (Keys.Control | Keys.Z)) { Navigate(false); return true; }
            if (keyData == (Keys.Control | Keys.Y)) { Navigate(true); return true; }
            if (keyData == (Keys.Control | Keys.A) && browser.ContainsFocus) { browser.SelectMatches(); return true; }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; ExitEditor(false); }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (!IsDisposed) SaveDraft();
            draft.Dispose();
            tips.Dispose();
        }
        base.Dispose(disposing);
    }
}
