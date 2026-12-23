using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed class FilterPanel : UserControl
{
    private static readonly Color Surface = Color.FromArgb(21, 25, 34);
    private static readonly Color Well = Color.FromArgb(13, 16, 23);
    private static readonly Color Ink = Color.FromArgb(234, 240, 250);
    private static readonly Color Muted = Color.FromArgb(169, 182, 202);
    private static readonly Color Accent = Color.FromArgb(135, 214, 175);
    private static readonly Color Warning = Color.FromArgb(255, 193, 108);
    private static readonly StringComparer KeysComparer = StringComparer.OrdinalIgnoreCase;

    private readonly ComboBox source = Picker("Base filter");
    private readonly CheckBox hourly = Toggle("Update hourly");
    private readonly CheckBox notify = Toggle("Notify on update");
    private readonly ComboBox currency = Picker("Currency for both thresholds");
    private readonly NumericUpDown hide = Threshold("Hide below");
    private readonly NumericUpDown highlight = Threshold("Highlight from");
    private readonly TextBox search = new TextBox { AccessibleName = "Search items and categories", BackColor = Well,
        ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle, Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly ComboBox category = Picker("Filter by category");
    private readonly CheckBox manual = Toggle("Overrides only");
    private readonly DataGridView grid = new DataGridView();
    private readonly Label selected = Caption("");
    private readonly Label status = Caption("");
    private readonly ToolTip tips = new ToolTip { AutoPopDelay = 25000 };
    private readonly Button apply, update, reset, show, hideRule, selectAll, jackpot;
    private readonly Dictionary<string, string> rules = new Dictionary<string, string>(KeysComparer);
    private FilterOptions saved;
    private FilterEntry[] entries = new FilterEntry[0], visible = new FilterEntry[0];
    private int sort = -1;
    private bool descending, rebuilding, busy, warning;
    private string lastStatus;

    internal event Action<FilterOptions> Apply;
    internal event Action UpdateNow;
    internal event Action JackpotRequested;

    public FilterPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Surface;
        ForeColor = Ink;
        AutoScroll = true;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7,
            MinimumSize = new Size(620, 338), Padding = new Padding(11, 6, 11, 5) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (int height in new[] { 36, 33, 39, 0, 40, 45, 24 })
            layout.RowStyles.Add(height == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));

        update = Command("Update now", delegate { if (UpdateNow != null) UpdateNow(); });
        layout.Controls.Add(Strip(1, Caption("Base"), source, hourly, notify, update), 0, 0);
        tips.SetToolTip(hourly, "Refresh prices and rebuild Poe2 Overlay.filter every hour while Poe2 Overlay is running.");
        tips.SetToolTip(notify, "Show update notifications in the Windows system tray.");
        highlight.Minimum = .01m;
        jackpot = Command("Jackpot", delegate { if (JackpotRequested != null) JackpotRequested(); });
        tips.SetToolTip(jackpot, "Configure jackpot alerts.");
        currency.Width=80;
        currency.Items.AddRange(new[]{"ex","chaos","div"});
        currency.SelectedIndex=0;
        layout.Controls.Add(Strip(5, currency, Caption("Hide below"), hide, Caption("Highlight from"),
            highlight, Caption("Per stack"), jackpot), 0, 1);
        tips.SetToolTip(currency, "Currency used by both thresholds. The price column shows unit values in ex.");
        tips.SetToolTip(hide, "Set to 0 to turn off price-based hiding.");
        tips.SetToolTip(highlight, "Highlight items at or above this price. Currency uses the full stack value.");

        category.Width = 153;
        var clear = Command("Clear", delegate
        {
            search.Clear();
            if (category.Items.Count != 0) category.SelectedIndex = 0;
            manual.Checked = false;
            search.Focus();
        });
        tips.SetToolTip(clear, "Clear search and category filters. Your rules stay in place.");
        tips.SetToolTip(search, "Search by item name or category. Press Ctrl+F to return here.");
        layout.Controls.Add(Strip(1, Caption("Search"), search, category, manual, clear), 0, 2);

        ConfigureGrid();
        layout.Controls.Add(grid, 0, 3);
        selectAll = Command("Select all", delegate { grid.SelectAll(); });
        tips.SetToolTip(selectAll, "Select all matching items. Use Ctrl or Shift to select individual rows or a range.");
        reset = Command("Auto", delegate { SetRule(null); });
        show = Command("Always show", delegate { SetRule("Show"); });
        hideRule = Command("Always hide", delegate { SetRule("Hide"); });
        tips.SetToolTip(reset, "Remove the selected overrides and use automatic filter rules.");
        show.ForeColor = Accent;
        hideRule.ForeColor = Warning;
        layout.Controls.Add(Strip(1, selectAll, selected, reset, show, hideRule), 0, 4);

        status.AutoSize = false;
        status.Dock = DockStyle.Fill;
        status.AutoEllipsis = true;
        apply = Command("Apply", Save);
        apply.MinimumSize = new Size(120, 34);
        apply.BackColor = Color.FromArgb(39, 94, 82);
        apply.FlatAppearance.BorderColor = Color.FromArgb(70, 162, 136);
        tips.SetToolTip(apply, "Save your settings and rebuild Poe2 Overlay.filter now.");
        layout.Controls.Add(Strip(0, status, apply), 0, 5);
        layout.Controls.Add(Caption("In PoE2, select Poe2 Overlay once. Refresh the filter in game after each update."), 0, 6);
        Controls.Add(layout);

        source.SelectedIndexChanged += delegate
        {
            var choice = source.SelectedItem as FilterSource;
            tips.SetToolTip(source, choice == null ? "" : choice.Name + (String.IsNullOrEmpty(choice.Path) ? "" : "\n" + choice.Path));
            UpdateActions();
        };
        hourly.CheckedChanged += delegate { UpdateActions(); };
        currency.SelectedIndexChanged += delegate { UpdateActions(); };
        notify.CheckedChanged += delegate { UpdateActions(); };
        hide.ValueChanged += delegate { UpdateActions(); };
        highlight.ValueChanged += delegate { UpdateActions(); };
        search.TextChanged += delegate { Render(false); };
        category.SelectedIndexChanged += delegate { if (!rebuilding) Render(false); };
        manual.CheckedChanged += delegate { Render(false); };
        grid.SelectionChanged += delegate { if (!rebuilding) RefreshSelection(); };
        ShowStatus("Choose a base filter and click Apply to create Poe2 Overlay.filter.", false, false);
        RefreshSelection();
    }

    internal void Setup(FilterOptions options, FilterSource[] sources, FilterEntry[] initial)
    {
        saved = null;
        options = options ?? new FilterOptions();
        rules.Clear();
        foreach (var pair in options.Rules) rules[pair.Key] = pair.Value;
        hourly.Checked = options.Enabled;
        currency.SelectedItem = options.Currency;
        notify.Checked = options.Notify;
        hide.Value = Math.Max(hide.Minimum, Math.Min(hide.Maximum, options.HideBelow));
        highlight.Value = Math.Max(highlight.Minimum, Math.Min(highlight.Maximum, options.Highlight));
        source.Items.Clear();
        source.Items.AddRange(sources);
        source.SelectedItem = sources.FirstOrDefault(s => KeysComparer.Equals(s.Id, options.Source)) ?? sources.FirstOrDefault();
        saved = Draft();
        RefreshEntries(initial);
        if (visible.Length > 0) grid.Rows[0].Selected = true;
        UpdateActions();
    }

    internal void ShowStatus(string message, bool warning, bool busy)
    {
        this.busy = busy;
        this.warning = warning;
        lastStatus = message ?? "";
        UpdateActions();
    }

    internal void RefreshEntries(FilterEntry[] items)
    {
        // Refresh only the market data. Keep all unsaved choices, even for
        // items temporarily absent from the current league's price feed.
        var incoming = items ?? new FilterEntry[0];
        var missing = rules.Keys.Except(incoming.Select(e => e.Key), KeysComparer);
        entries = incoming.Concat(missing.Select(key => new FilterEntry {
            Key = key, Name = key, Category = "Unavailable", Status = "No data" })).ToArray();
        string current = category.SelectedItem as string;
        rebuilding = true;
        category.BeginUpdate();
        try
        {
            category.Items.Clear();
            category.Items.Add("All categories");
            category.Items.AddRange(entries.Select(e => e.Category).Where(s => !String.IsNullOrEmpty(s))
                .Distinct(KeysComparer).OrderBy(s => s, KeysComparer).ToArray());
            category.SelectedIndex = Math.Max(0, category.Items.IndexOf(current ?? ""));
        }
        finally { category.EndUpdate(); rebuilding = false; }
        Render(true);
    }

    private FilterOptions Draft()
    {
        var chosen = source.SelectedItem as FilterSource;
        return new FilterOptions { Source = chosen == null ? "" : chosen.Id, Enabled = hourly.Checked,
            Notify = notify.Checked, HideBelow = hide.Value, Highlight = highlight.Value, Currency = currency.Text,
            Rules = new Dictionary<string, string>(rules, KeysComparer) };
    }

    private void Save()
    {
        if (Apply == null || busy || source.SelectedIndex < 0) return;
        saved = Draft();
        UpdateActions();
        Apply(Draft());
    }

    private void UpdateActions()
    {
        var chosen = source.SelectedItem as FilterSource;
        bool changed = saved != null && (saved.Currency!=currency.Text || saved.Enabled != hourly.Checked || saved.Notify != notify.Checked ||
            saved.HideBelow != hide.Value || saved.Highlight != highlight.Value ||
            chosen == null || saved.Source != chosen.Id || saved.Rules.Count != rules.Count ||
            rules.Any(r => !saved.Rules.ContainsKey(r.Key) || saved.Rules[r.Key] != r.Value));
        bool invalid = hide.Value > highlight.Value;
        status.Text = invalid ? "Hide below must be less than or equal to Highlight from." : lastStatus;
        status.ForeColor = invalid || warning ? Warning : busy ? Muted : Accent;
        tips.SetToolTip(status, status.Text);
        apply.Enabled = !busy && chosen != null && !invalid;
        jackpot.Enabled = !busy;
        apply.Text = changed ? "Apply changes" : "Apply";
        update.Enabled = !busy && chosen != null && !changed;
        update.Text = busy ? "Updating…" : "Update now";
        tips.SetToolTip(update, changed ? "Click Apply changes to save your edits and update now." :
            "Update prices and rebuild the saved filter now.");
    }

    private string Rule(FilterEntry item)
    {
        string rule;
        return rules.TryGetValue(item.Key, out rule) ? rule : "Auto";
    }

    private IEnumerable<int> Selection()
    {
        const DataGridViewElementStates state = DataGridViewElementStates.Selected;
        for (int i = grid.Rows.GetFirstRow(state); i >= 0; i = grid.Rows.GetNextRow(i, state))
            yield return i;
    }

    private void SetRule(string value)
    {
        foreach (int i in Selection())
        {
            if (value == null) rules.Remove(visible[i].Key);
            else rules[visible[i].Key] = value;
        }
        if ((manual.Checked && value == null) || sort == 3) Render(true);
        else grid.Invalidate();
        UpdateActions();
    }

    private void RefreshSelection()
    {
        int count = grid.Rows.GetRowCount(DataGridViewElementStates.Selected);
        selected.Text = count.ToString("N0") + " selected";
        selectAll.Text = "Select all (" + visible.Length.ToString("N0") + ")";
        selectAll.Enabled = visible.Length > 0;
        reset.Enabled = show.Enabled = hideRule.Enabled = count > 0;
    }

    private void Render(bool preserve)
    {
        var kept = preserve ? new HashSet<string>(Selection().Select(i => visible[i].Key), KeysComparer) : null;
        int top = preserve ? grid.FirstDisplayedScrollingRowIndex : -1;
        string[] terms = search.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var filtered = entries.Where(e => (category.SelectedIndex <= 0 || KeysComparer.Equals(e.Category, category.Text))
            && (!manual.Checked || rules.ContainsKey(e.Key))
            && terms.All(t => e.Name.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0 ||
                e.Category.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0));
        if (sort >= 0)
        {
            if (sort == 2)
                filtered = filtered.OrderBy(e => !e.Price.HasValue).ThenBy(e => descending ? -e.Price : e.Price);
            else
            {
                Func<FilterEntry, string> field = e => sort == 0 ? e.Name : sort == 1 ? e.Category :
                    sort == 3 ? Rule(e) : e.Status;
                filtered = descending ? filtered.OrderByDescending(field, KeysComparer) : filtered.OrderBy(field, KeysComparer);
            }
        }

        rebuilding = true;
        try
        {
            grid.CurrentCell = null;
            grid.ClearSelection();
            visible = filtered.ToArray();
            grid.RowCount = visible.Length;
            if (kept != null)
            {
                grid.ClearSelection();
                for (int i = 0; i < visible.Length; i++)
                    if (kept.Contains(visible[i].Key)) grid.Rows[i].Selected = true;
            }
            else if (visible.Length != 0) grid.CurrentCell = grid[0, 0];
            if (visible.Length != 0 && grid.IsHandleCreated && grid.DisplayedRowCount(false) > 0)
                grid.FirstDisplayedScrollingRowIndex = Math.Min(visible.Length - 1, Math.Max(top, 0));
            grid.Invalidate();
        }
        finally { rebuilding = false; }
        RefreshSelection();
    }

    private void ConfigureGrid()
    {
        grid.AccessibleName = "Filter rules for items and gear";
        grid.Dock = DockStyle.Fill;
        grid.VirtualMode = grid.ReadOnly = grid.MultiSelect = true;
        grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = grid.AllowUserToResizeRows = false;
        grid.RowHeadersVisible = grid.EnableHeadersVisualStyles = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.BorderStyle = BorderStyle.None;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.GridColor = Color.FromArgb(45, 55, 72);
        grid.BackgroundColor = grid.DefaultCellStyle.BackColor = Well;
        grid.DefaultCellStyle.ForeColor = grid.DefaultCellStyle.SelectionForeColor = Ink;
        grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(48, 70, 98);
        grid.ColumnHeadersDefaultCellStyle.BackColor = grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(37, 48, 64);
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Ink;
        grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        grid.ColumnHeadersHeight = 29;
        grid.RowTemplate.Height = 26;
        string[] titles = { "Item", "Category", "Price (ex)", "Rule", "Last result" };
        int[] weights = { 35, 18, 16, 12, 19 };
        for (int i = 0; i < titles.Length; i++)
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = titles[i], FillWeight = weights[i],
                SortMode = DataGridViewColumnSortMode.Programmatic });
        grid.Columns[2].HeaderCell.ToolTipText = "Price per unit in ex. Gear shows the highest qualifying item-level band.";
        grid.Columns[3].HeaderCell.ToolTipText = "Auto uses the filter rules. Show and Hide are your manual overrides.";
        grid.Columns[4].HeaderCell.ToolTipText = "Result from the last filter update. Click Apply after editing rules.";
        grid.ColumnHeaderMouseClick += delegate(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.ColumnIndex < 0 || e.Button != MouseButtons.Left) return;
            if (sort >= 0) grid.Columns[sort].HeaderCell.SortGlyphDirection = SortOrder.None;
            descending = sort == e.ColumnIndex ? !descending : e.ColumnIndex == 2;
            sort = e.ColumnIndex;
            grid.Columns[sort].HeaderCell.SortGlyphDirection = descending ? SortOrder.Descending : SortOrder.Ascending;
            Render(false);
        };
        grid.CellValueNeeded += delegate(object sender, DataGridViewCellValueEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= visible.Length) return;
            var row = visible[e.RowIndex];
            switch (e.ColumnIndex)
            {
                case 0: e.Value = row.Name; break;
                case 1: e.Value = row.Category; break;
                case 2: e.Value = !row.Price.HasValue ? "—" : row.Price > 0 && row.Price < .01m ? "<0.01" :
                    row.Price.Value.ToString("#,0.##"); break;
                case 3: e.Value = Rule(row); break;
                case 4: e.Value = row.Status; break;
            }
        };
        grid.CellFormatting += delegate(object sender, DataGridViewCellFormattingEventArgs e)
        {
            string text = e.Value as string ?? "";
            if (e.ColumnIndex == 3)
                e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = text == "Hide" ? Warning : text == "Show" ? Accent : Muted;
            if (e.ColumnIndex == 4)
                e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor =
                    text.StartsWith("Potential") ? Color.FromArgb(243,168,255) :
                    text.StartsWith("Highlight") ? Color.FromArgb(115,235,245) :
                    text.StartsWith("Gold") ? Color.FromArgb(255,218,126) :
                    text.Contains("hide") || text.Contains("STALE") ? Warning : Muted;
        };
        grid.Paint += delegate(object sender, PaintEventArgs e)
        {
            if (visible.Length != 0) return;
            var region = grid.ClientRectangle;
            region.Y += grid.ColumnHeadersHeight;
            region.Height -= grid.ColumnHeadersHeight;
            TextRenderer.DrawText(e.Graphics, manual.Checked ? "No matching overrides." : "No matching items.",
                grid.Font, region, Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        };
    }

    private static TableLayoutPanel Strip(int flex, params Control[] controls)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 1,
            ColumnCount = controls.Length, Margin = Padding.Empty };
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (int i = 0; i < controls.Length; i++)
        {
            row.ColumnStyles.Add(i == flex ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.AutoSize));
            row.Controls.Add(controls[i], i, 0);
        }
        return row;
    }

    private static ComboBox Picker(string name)
    {
        return new FilterPicker { AccessibleName = name, DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat, BackColor = Well, ForeColor = Ink, DropDownWidth = 320,
            Anchor = AnchorStyles.Left | AnchorStyles.Right };
    }

    // Keep the native selection list and keyboard behavior. Paint the
    // closed field so long filter names have a consistent dark background.
    private sealed class FilterPicker : ComboBox
    {
        public FilterPicker()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Well);
            ControlPaint.DrawBorder(e.Graphics, ClientRectangle, Focused ? Accent : Color.FromArgb(83, 95, 115),
                ButtonBorderStyle.Solid);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(4, 0, Math.Max(0, Width - 25), Height),
                Ink, TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                TextFormatFlags.SingleLine);
            int x = Width - 11, y = Height / 2;
            using (var pen = new Pen(Muted, 1.5f))
                e.Graphics.DrawLines(pen, new[] { new Point(x - 4, y - 2), new Point(x, y + 2), new Point(x + 4, y - 2) });
        }

        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            base.OnSelectedIndexChanged(e);
            Invalidate();
        }
    }

    private static NumericUpDown Threshold(string name)
    {
        return new NumericUpDown { AccessibleName = name, DecimalPlaces = 2, Maximum = 100000m, Increment = .1m,
            BackColor = Well, ForeColor = Ink, Width = 90, BorderStyle = BorderStyle.FixedSingle, Anchor = AnchorStyles.Left };
    }

    private static CheckBox Toggle(string text)
    {
        return new CheckBox { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(7, 0, 5, 0) };
    }

    private static Label Caption(string text)
    {
        return new Label { Text = text, AutoSize = true, UseMnemonic = false, ForeColor = Muted,
            TextAlign = ContentAlignment.MiddleLeft, Anchor = AnchorStyles.Left };
    }

    private static Button Command(string text, Action action)
    {
        var button = new ActionButton { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Right, MinimumSize = new Size(58, 29), FlatStyle = FlatStyle.Flat,
            ForeColor = Ink, BackColor = Color.FromArgb(38, 49, 67), Margin = new Padding(3, 1, 3, 1) };
        button.FlatAppearance.BorderColor = Color.FromArgb(81, 98, 124);
        button.Click += delegate { action(); };
        return button;
    }

    // The default disabled foreground is nearly black on a dark panel.
    private sealed class ActionButton : Button
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled) { base.OnPaint(e); return; }
            e.Graphics.Clear(Surface);
            ControlPaint.DrawBorder(e.Graphics, ClientRectangle, Color.FromArgb(54, 65, 84), ButtonBorderStyle.Solid);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != (Keys.Control | Keys.F)) return base.ProcessCmdKey(ref msg, keyData);
        search.Focus();
        search.SelectAll();
        return true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) tips.Dispose();
        base.Dispose(disposing);
    }
}
