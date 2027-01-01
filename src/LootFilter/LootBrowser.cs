using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

// Keep the list independent from the draft. Filtering or selecting a row
// never creates a rule. All bulk operations use the visible selection only.
internal sealed class LootBrowser : Panel
{
    internal enum Choice { Show, Hide, Inherit }
    internal event Action SelectionChanged;
    internal event Action<Choice> Choose;
    internal event Action PasteRequested;
    private readonly TextBox search = new TextBox { Name = "FindLoot", BorderStyle = BorderStyle.None,
        BackColor = LootTheme.Bg, ForeColor = LootTheme.Text, Font = new Font("Segoe UI", 10) };
    private readonly Panel searchBox = new DeskCard(true) { Padding = Padding.Empty, Cursor = Cursors.IBeam };
    private readonly Label hint = LootTheme.Label("Find an item, base or category…", 10);
    private readonly Button paste = LootTheme.Button("Paste item", glyph: "\uE77F");
    private readonly DeskButton clear = LootTheme.Button("×");
    private readonly Button[] tabs = { LootTheme.Tab("All"), LootTheme.Tab("Currency"),
        LootTheme.Tab("Gear"), LootTheme.Tab("Uniques"), LootTheme.Tab("My rules"), LootTheme.Tab("On screen") };
    private const int GearTab = 2, UniqueTab = 3, RulesTab = 4, ScreenTab = 5;
    // One row per base, with the scanned variant kept only for this snapshot.
    private readonly Dictionary<string, LootVariant> seen = new Dictionary<string, LootVariant>(StringComparer.OrdinalIgnoreCase);
    private readonly ComboBox group = LootTheme.Picker();
    private readonly Label count = LootTheme.Label("");
    private readonly Button all = LootTheme.Button("Select all");
    private readonly Button visible = LootTheme.Button("Show"), hidden = LootTheme.Button("Hide"),
        inherit = LootTheme.Button("Use base");
    private readonly Label empty = LootTheme.Label("No matches. Clear your search or change the category.");
    private readonly ListBox list = new ListBox { Name = "LootItems", DrawMode = DrawMode.OwnerDrawFixed,
        BackColor = LootTheme.Panel, ForeColor = LootTheme.Text, BorderStyle = BorderStyle.None,
        IntegralHeight = false, SelectionMode = SelectionMode.MultiExtended };
    private readonly Font semibold = new Font("Segoe UI Semibold", 9.5f);
    private readonly ToolTip tips = new ToolTip();
    private FilterEntry[] entries = new FilterEntry[0];
    private LootProfile profile;
    private bool syncing;
    private int tab;
    private float scale = 1;
    private const string Missing = "Unavailable";
    internal FilterEntry[] Selection { get { return list.SelectedItems.Cast<FilterEntry>().ToArray(); } }

    internal LootBrowser()
    {
        BackColor = LootTheme.Panel;
        DoubleBuffered = true;
        Controls.AddRange(new Control[] { searchBox, paste, group, list, empty, count, all, visible, hidden, inherit });
        DeskTheme.Dark(list);
        searchBox.Controls.AddRange(new Control[] { search, clear, hint });
        searchBox.Paint += delegate(object sender, PaintEventArgs e) {
            TextRenderer.DrawText(e.Graphics, "\uE721", DeskTheme.Symbols, new Rectangle(Px(2), 0, Px(32), searchBox.Height),
                search.Focused ? LootTheme.Accent : LootTheme.Muted, DeskTheme.Line | TextFormatFlags.HorizontalCenter);
        };
        hint.ForeColor = count.ForeColor = empty.ForeColor = LootTheme.Muted;
        searchBox.Click += delegate { search.Focus(); };
        hint.Click += delegate { search.Focus(); };
        empty.AutoSize = count.AutoSize = false;
        empty.TextAlign = ContentAlignment.MiddleCenter;
        count.TextAlign = ContentAlignment.MiddleLeft;
        clear.Quiet = true;
        search.AccessibleName = "Find loot";
        clear.AccessibleName = "Clear search";
        paste.Name = "PasteLoot";
        group.AccessibleName = "Filter by category or equipment type";
        tips.SetToolTip(paste, "Copy an item in PoE2, then paste it here with Ctrl+V.");
        tips.SetToolTip(all, "Select all matching items (Ctrl+A). Use Ctrl or Shift to select several rows.");
        tips.SetToolTip(inherit, "Remove the selected overrides and use the underlying filter.");
        tips.SetToolTip(visible, "Always show matching drops with your chosen style.");
        tips.SetToolTip(hidden, "Hide matching drops. A rule on the Uniques tab takes priority over gear rules.");
        tabs[UniqueTab].Name = "LootUniques";
        tips.SetToolTip(tabs[UniqueTab], "Style unique gear and tablets. All uniques with the same base share one rule.");
        for (int i = 0; i < tabs.Length; i++)
        {
            int index = i;
            Controls.Add(tabs[i]);
            tabs[i].Click += delegate { ChangeTab(index); };
        }
        tabs[ScreenTab].Visible = false;
        tips.SetToolTip(tabs[ScreenTab], "Items from your last screen pick. Pick loot again to refresh.");
        search.TextChanged += delegate { RefreshSearch(); };
        search.GotFocus += delegate { UpdateHint(); };
        search.LostFocus += delegate { UpdateHint(); };
        search.KeyDown += delegate(object sender, KeyEventArgs e) {
            if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Enter) { list.Focus(); e.SuppressKeyPress = true; }
        };
        clear.Click += delegate { search.Clear(); search.Focus(); };
        paste.Click += delegate { if (PasteRequested != null) PasteRequested(); };
        group.SelectedIndexChanged += delegate { if (!syncing) Rebuild(); };
        list.DrawItem += DrawItem;
        list.SelectedIndexChanged += delegate { if (!syncing) Changed(); };
        all.Click += delegate { SelectMatches(); };
        visible.Click += delegate { Request(Choice.Show); };
        hidden.Click += delegate { Request(Choice.Hide); };
        inherit.Click += delegate { Request(Choice.Inherit); };
        visible.ForeColor = LootTheme.Mint;
        hidden.ForeColor = LootTheme.Rose;
        Resize += delegate { Arrange(); };
    }

    private void Request(Choice choice)
    {
        if (Choose != null && list.SelectedIndex >= 0) Choose(choice);
    }

    internal void Find() { search.Focus(); search.SelectAll(); }
    internal bool Typing { get { return search.Focused; } }
    internal bool Picking { get { return group.DroppedDown; } }

    internal void RevealSelection()
    {
        if (list.SelectedIndex >= 0) list.TopIndex = Math.Max(0, list.SelectedIndex - 3);
    }

    internal void SelectMatches()
    {
        if (list.Items.Count == 0) return;
        syncing = true;
        list.BeginUpdate();
        try { for (int i = 0; i < list.Items.Count; i++) list.SetSelected(i, true); }
        finally { list.EndUpdate(); syncing = false; }
        list.Focus();
        Changed();
    }

    private int Px(int units) { return (int)Math.Round(units * scale); }

    internal void SetScale(float dpi)
    {
        scale = dpi;
        list.ItemHeight = Px(34);
        Arrange();
    }

    private void Arrange()
    {
        int pad = Px(12), right = Width - pad, gap = Px(6), footer = Height - Px(45);
        if (Width < Px(332) || Height < Px(165)) return;
        int searchWidth = Width - pad * 2 - Px(102);
        searchBox.SetBounds(pad, pad, searchWidth, Px(34));
        clear.SetBounds(searchWidth - Px(31), Px(3), Px(28), Px(28));
        search.SetBounds(Px(34), (searchBox.Height - search.PreferredHeight) / 2, searchWidth - Px(67), search.PreferredHeight);
        hint.Location = new Point(search.Left - Px(2), search.Top);
        paste.SetBounds(right - Px(96), pad, Px(96), Px(34));
        int x = pad;
        int[] widths = Width < Px(520) ? new[] { 34, 68, 44, 62, 66, 78 } : new[] { 40, 76, 50, 70, 76, 87 };
        for (int i = 0; i < tabs.Length; i++)
        {
            if (i == ScreenTab && seen.Count == 0) continue;
            tabs[i].SetBounds(x, Px(55), Px(widths[i]), Px(29));
            x += Px(widths[i] + 3);
        }
        bool wrap = tab != 1 && tab != ScreenTab && right - x - gap < Px(105);
        int top = Px(wrap ? 128 : 95);
        group.SetBounds(wrap ? pad : x + gap, Px(wrap ? 92 : 58), right - (wrap ? pad : x + gap), group.PreferredHeight);
        group.DropDownWidth = Math.Max(group.Width, Px(195));
        list.SetBounds(pad, top, Width - 2 * pad, footer - top - Px(10));
        empty.Bounds = list.Bounds;
        inherit.SetBounds(right - Px(80), footer, Px(80), Px(33));
        hidden.SetBounds(inherit.Left - Px(63) - gap, footer, Px(63), Px(33));
        visible.SetBounds(hidden.Left - Px(65) - gap, footer, Px(65), Px(33));
        all.SetBounds(visible.Left - Px(83) - gap, footer, Px(77), Px(33));
        count.SetBounds(pad, footer, all.Left - pad, Px(33));
    }

    internal void Populate(LootProfile current, FilterEntry[] available, bool keep)
    {
        profile = current;
        // Keep one candidate per base for the reader. Only an explicit
        // unique title can select the other rule during a scan.
        var choices = available.Concat(available.Where(e => e.SupportsUnique).Select(e => e.UniqueVersion())).ToArray();
        var valid = new HashSet<string>(choices.Select(e => e.Key), StringComparer.OrdinalIgnoreCase);
        foreach (string key in seen.Keys.Where(k => !valid.Contains(k)).ToArray()) seen.Remove(key);
        tabs[ScreenTab].Visible = seen.Count != 0;
        if (tab == ScreenTab && seen.Count == 0) tab = 0;
        Arrange();
        var missing = current.Rules.Keys.Where(k => !valid.Contains(k)).Select(k => new FilterEntry {
            Key = k, Name = k, Category = Missing
        }).ToArray();
        entries = missing.Concat(choices).ToArray();
        if (missing.Length != 0) SwitchTo(RulesTab, "", missing[0].Key);
        else if (keep) SwitchTo(tab, search.Text, null, true);
        else
        {
            string key = current.Rules.Count == 0 ? "Divine Orb" : current.Rules.Keys.First();
            SwitchTo(key.StartsWith(FilterEntry.UniquePrefix, StringComparison.OrdinalIgnoreCase) ? UniqueTab : 0, "", key);
        }
    }

    internal void ShowRules() { SwitchTo(RulesTab, ""); }

    internal void ShowLinkedRules(string[] keys)
    {
        SwitchTo(RulesTab, "", null, false, keys);
        RevealSelection();
    }

    internal void Locate(string name)
    {
        var unique = entries.FirstOrDefault(e => e.UniqueOnly && e.Name == name && e.Category != Missing);
        if (unique == null) SwitchTo(0, name);
        else SwitchTo(UniqueTab, unique.BaseName, unique.Key);
        if (list.Items.Count != 0) list.Focus();
    }

    internal void ShowPicked(FilterEntry picked, IEnumerable<FilterEntry> drops)
    {
        seen.Clear();
        foreach (var drop in drops)
        {
            LootVariant variants;
            seen.TryGetValue(drop.Key, out variants);
            seen[drop.Key] = variants | drop.Variant;
        }
        // Keep the clicked label in the preview even if a second copy of
        // the same base has a different prefix in the same snapshot.
        seen[picked.Key] = picked.Variant;
        tabs[ScreenTab].Visible = true;
        Arrange();
        SwitchTo(ScreenTab, "", picked.Key);
        list.Focus();
        UpdateHint();
    }

    private void ChangeTab(int mode)
    {
        // Follow a scan or selection across rarity scopes, including Ctrl-click
        // groups. Clear a variant prefix that would exclude the other scope.
        var selected = Selection;
        bool project = selected.Length > 0 && (mode == UniqueTab && selected.All(e => e.SupportsUnique || e.Regular != null) ||
            mode == GearTab && selected.All(e => e.Regular != null && e.Regular.Gear) ||
            mode == 0 && tab == UniqueTab && selected.All(e => e.Regular != null));
        string query = mode == RulesTab || mode == ScreenTab ? "" : search.Text;
        if (project && (tab == ScreenTab || !selected.All(e =>
            e.BaseName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0))) query = "";
        if (mode == UniqueTab && tab != UniqueTab && !project) query = "";
        SwitchTo(mode, query, null, false, project ? selected.Select(e =>
            mode == UniqueTab ? e.UniqueKey : e.Regular.Key).ToArray() : null);
    }

    private void SwitchTo(int mode, string query = null, string key = null, bool preserve = false, string[] projected = null)
    {
        string old = preserve ? group.SelectedItem as string : null;
        syncing = true;
        try
        {
            tab = mode;
            if (query != null) search.Text = query;
            for (int i = 0; i < tabs.Length; i++)
            {
                tabs[i].BackColor = i == mode ? LootTheme.Selected : LootTheme.Panel;
                tabs[i].ForeColor = i == UniqueTab ? LootTheme.Gold : i == mode ? LootTheme.Text : LootTheme.Muted;
            }
            bool families = mode == GearTab || mode == UniqueTab;
            var names = entries.Where(e => !families || (mode == UniqueTab ? e.SupportsUnique : e.Gear))
                .Select(e => families ? LootGear.Family(e) : e.Category).Distinct().OrderBy(n => n);
            group.Items.Clear();
            group.Items.Add(mode == GearTab ? "All gear" : "All categories");
            foreach (string name in names) group.Items.Add(name);
            group.SelectedIndex = old != null && group.Items.Contains(old) ? group.Items.IndexOf(old) : 0;
            group.Visible = mode != 1 && mode != ScreenTab;
        }
        finally { syncing = false; }
        Arrange();
        UpdateHint();
        Rebuild(key, preserve, projected);
    }

    private void UpdateHint()
    {
        hint.Text = tab == ScreenTab ? "Find a drop from this scan…" :
            tab == UniqueTab ? "Find a unique by base, e.g. Heavy Belt…" : "Find an item, base or category…";
        clear.Visible = search.TextLength != 0;
        hint.Visible = search.TextLength == 0 && !search.Focused;
        if (hint.Visible) hint.BringToFront();
    }

    private void RefreshSearch()
    {
        UpdateHint();
        if (!syncing) Rebuild();
    }

    private void Rebuild(string key = null, bool preserve = false, string[] projected = null)
    {
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (preserve) foreach (var e in Selection) selected.Add(e.Key);
        if (key != null) selected.Add(key);
        if (projected != null) selected.UnionWith(projected);
        string category = group.SelectedIndex > 0 ? (string)group.SelectedItem : null;
        string query = search.Text.Trim();
        string[] tokens = query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        // Select all in the default list must never opt uniques into an
        // ordinary bulk edit. Ask for unique rows by tab, category or name.
        bool uniqueSearch = tab == 0 && (category == "Uniques" ||
            tokens.Any(t => t.Equals("unique", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("uniques", StringComparison.OrdinalIgnoreCase)) ||
            FilterCatalog.IsTabletTitle(query));
        var matches = entries.Where(e => (tab != 1 || e.Category == "Currency") && (tab != GearTab || e.Gear)
            && (tab != 0 || e.UniqueOnly == uniqueSearch)
            && (tab != UniqueTab || e.UniqueOnly && e.Category != Missing)
            && (tab != RulesTab || profile.Rules.ContainsKey(e.Key))
            && (tab != ScreenTab || seen.ContainsKey(e.Key) && e.Category != Missing)
            && (category == null || (tab == GearTab || tab == UniqueTab ? LootGear.Family(e) : e.Category) == category ||
                uniqueSearch && e.Regular != null && e.Regular.Category == category))
            .Select(e => tab == ScreenTab && seen[e.Key] != LootVariant.Unknown ? e.WithVariant(seen[e.Key]) : e)
            .Where(e => tokens.All(t => e.DropName.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (e.UniqueOnly && t.Equals("uniques", StringComparison.OrdinalIgnoreCase)) ||
                (e.Variant != LootVariant.Unknown && e.Variant.ToString().IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0) ||
                LootGear.Family(e).IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0 ||
                e.Regular != null && e.Regular.UniqueTitles != null &&
                    e.Regular.UniqueTitles.Any(title => title.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0)))
            .OrderBy(e => e.Name.Equals(query, StringComparison.OrdinalIgnoreCase) ||
                e.BaseName.Equals(query, StringComparison.OrdinalIgnoreCase) ? 0 :
                e.Category == Missing ? 1 : e.Category == "Currency" ? 2 : 3).ToArray();
        int top = list.TopIndex;
        syncing = true;
        list.BeginUpdate();
        try
        {
            list.Items.Clear();
            list.Items.AddRange(matches);
            for (int i = 0; i < matches.Length; i++)
                if (selected.Contains(matches[i].Key)) list.SetSelected(i, true);
            if (list.SelectedIndex < 0 && matches.Length != 0) list.SelectedIndex = 0;
            if (matches.Length > 0) list.TopIndex = preserve ? Math.Min(Math.Max(0, top), matches.Length - 1) :
                Math.Max(0, list.SelectedIndex - 3);
        }
        finally { list.EndUpdate(); syncing = false; }
        empty.Text = tab == RulesTab && profile.Rules.Count == 0 ? "No overrides yet. Choose an item and select Show or Hide." :
            "No matches. Clear your search or change the category.";
        empty.Visible = matches.Length == 0;
        list.Visible = matches.Length > 0;
        Changed();
    }

    private void Changed()
    {
        var selection = Selection;
        bool any = selection.Length > 0;
        visible.Enabled = hidden.Enabled = any && !selection.Any(e => e.Category == Missing);
        inherit.Enabled = selection.Any(e => profile.Rules.ContainsKey(e.Key));
        all.Enabled = list.Items.Count > 0;
        count.Text = selection.Length > 1 ? selection.Length + " selected" :
            list.Items.Count == 1 ? "1 item" : list.Items.Count.ToString("N0") + " items";
        if (SelectionChanged != null) SelectionChanged();
    }

    internal void RefreshRows(bool removed)
    {
        if (removed && (tab == RulesTab || entries.Any(e => e.Category == Missing)))
        {
            entries = entries.Where(e => e.Category != Missing || profile.Rules.ContainsKey(e.Key)).ToArray();
            Rebuild(null, true);
            return;
        }
        inherit.Enabled = Selection.Any(e => profile.Rules.ContainsKey(e.Key));
        list.Invalidate();
    }

    private void DrawItem(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= list.Items.Count) return;
        var item = (FilterEntry)list.Items[e.Index];
        var box = e.Bounds;
        bool active = (e.State & DrawItemState.Selected) != 0;
        LootRule rule;
        profile.Rules.TryGetValue(item.Key, out rule);
        Color ink = rule == null ? LootTheme.Muted : rule.Hidden ? LootTheme.Rose : LootTheme.Mint;
        using (var brush = new SolidBrush(e.Index % 2 == 0 ? LootTheme.Panel : DeskTheme.Rail))
        {
            e.Graphics.FillRectangle(brush, box);
            if (active)
            {
                DeskTheme.Box(e.Graphics, Rectangle.Inflate(box, 0, -Px(1)), Px(6), LootTheme.Selected, LootTheme.Selected);
                brush.Color = LootTheme.Accent;
                e.Graphics.FillRectangle(brush, 0, box.Top + Px(7), Px(3), box.Height - Px(14));
            }
            if (rule != null && !rule.Hidden)
            {
                brush.Color = ColorTranslator.FromHtml(rule.BackgroundColor);
                var style = new Rectangle(Px(11), box.Top + (box.Height - Px(11)) / 2, Px(11), Px(11));
                e.Graphics.FillRectangle(brush, style);
                using (var edge = new Pen(ColorTranslator.FromHtml(rule.BorderColor), Px(2)))
                    e.Graphics.DrawRectangle(edge, style);
            }
        }
        int left = Px(rule != null && !rule.Hidden ? 31 : 11);
        int type = box.Width - Px(177), mode = box.Width - Px(64);
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(e.Graphics, item.DropName, semibold, new Rectangle(left, box.Top, type - left - Px(8), box.Height),
            item.UniqueOnly ? LootTheme.Gold : LootTheme.Text, flags);
        string detail = LootGear.Family(item);
        if (rule != null && rule.MinStack > 1)
            detail = (rule.BelowStack ? "Stack < " : "Stack ≥ ") + rule.MinStack.ToString("N0");
        if (rule != null && item.Gear && (rule.MinLevel > 1 || rule.Rarity != "Any"))
            detail = (rule.Rarity == "Any" ? "Gear" : rule.Rarity) + (rule.MinLevel > 1 ? " · iLvl " + rule.MinLevel + "+" : "");
        if (rule != null && rule.HideBelowTier != 0)
            detail = rule.MinLevel > 1 ? "iLvl " + rule.MinLevel + "+ · T" + rule.HideBelowTier + "+" :
                "Hide < T" + rule.HideBelowTier + (rule.Rarity != "Any" ? " · " + rule.Rarity : "");
        if (rule != null && rule.RarityTiers != null)
        {
            detail = rule.CommonTier() == 0 ? "Per rarity" : String.Join("/", LootRule.GearRarities
                .Where((name, index) => rule.TierFor(index) > 0).Select(name => name.Substring(0, 1)));
            if (rule.MinLevel > 1) detail += " · " + rule.MinLevel + "+";
        }
        if (rule != null && rule.RarityLevels != null)
            detail = "iLvl by rarity";
        if (rule != null && rule.Variants != LootVariant.All)
            detail = LootGear.VariantSummary(rule.Variants);
        else if (item.Variant != LootVariant.Unknown && item.DropName == item.Name)
            detail = item.Variant == LootVariant.Plain ? "Plain" : "Mixed variants";
        if (rule != null && rule.AlwaysShowTier > 0)
        {
            string exception = "T" + rule.AlwaysShowTier + "+";
            if (rule.RarityLevels != null)
                detail = "By rarity · " + exception;
            else if (rule.TierRequiresLevel && rule.MinLevel > 1)
                detail = rule.MinLevel + "+ · " + (rule.Variants == LootVariant.Exceptional && !rule.Hidden ? "Exc or " : "OR ") + exception;
            else if (rule.Variants == LootVariant.Exceptional && !rule.Hidden && rule.MinLevel == 1)
                detail = "Exc or " + exception;
            else if (rule.Variants == LootVariant.All)
                detail = (rule.MinLevel > 1 && !rule.Hidden ? "iLvl " + rule.MinLevel + "+ or " : "Always show ") + exception;
        }
        bool combinedHide = rule != null && rule.Hidden && rule.CommonTier() > 1 && rule.MinLevel > 1 &&
            rule.RarityLevels == null && rule.AlwaysShowTier == 0;
        if (combinedHide) detail = "ilvl < " + rule.MinLevel + " or < T" + rule.CommonTier();
        TextRenderer.DrawText(e.Graphics, detail, Font, new Rectangle(type, box.Top, mode - type, box.Height),
            item.Category == Missing ? LootTheme.Rose : LootTheme.Muted, flags);
        string action = rule == null ? "Base" : combinedHide ? "Hide" : rule.CommonTier() > 1 ? "T" + rule.CommonTier() +
            (rule.Hidden ? "+ base" : "+ show") : rule.Hidden ? "Hide" : "Show";
        TextRenderer.DrawText(e.Graphics, action, Font,
            new Rectangle(mode, box.Top, Px(53), box.Height), ink, flags | TextFormatFlags.Right);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { tips.Dispose(); semibold.Dispose(); }
        base.Dispose(disposing);
    }
}
