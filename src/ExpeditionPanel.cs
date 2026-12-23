using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

internal sealed class ExpeditionPanel : UserControl
{
    private static readonly Color Surface = Color.FromArgb(21, 25, 34);
    private static readonly Color Well = Color.FromArgb(13, 16, 23);
    private static readonly Color Ink = Color.FromArgb(234, 240, 250);
    private static readonly Color Muted = Color.FromArgb(169, 182, 202);
    private static readonly Color Accent = Color.FromArgb(135, 214, 175);
    private static readonly Color Warning = Color.FromArgb(255, 193, 108);

    private readonly Label leagueLabel = Caption("", Accent);
    private readonly Label shortcut = Caption("", Muted);
    private readonly Label heading = Caption("Last scan", Ink);
    private readonly Label legend = Caption("", Accent);
    private readonly Label reward = Caption("", Ink);
    private readonly Label status = Caption("", Muted);
    private readonly DataGridView grid = new DataGridView();
    private readonly Button trade = new Button();
    private string league;
    internal string League { get { return league; } }
    private ExpeditionResult[] lastScan;
    private string stashKind;
    private GroundLoot ground;
    private bool vendor;
    private string scanKeys, scanState;
    private DateTime scan;

    public event Action ShortcutChanged;

    public ExpeditionPanel(ShopSettings settings, Func<bool> saveSettings)
    {
        BackColor = Surface;
        ForeColor = Ink;
        Dock = DockStyle.Fill;
        AutoScroll = true;
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, MinimumSize = new Size(615, 350), Padding = new Padding(14, 8, 14, 6),
            ColumnCount = 2, RowCount = 7
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        foreach (int height in new[] { 30, 28, 34, 0, 35, 26, 35 })
            layout.RowStyles.Add(height == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
        layout.Controls.Add(leagueLabel, 0, 0);
        var useF6 = new CheckBox
        {
            Text = "Use F6 in PoE2", Anchor = AnchorStyles.Right, AutoSize = true, Checked = settings.ExpeditionF6
        };
        useF6.CheckedChanged += delegate
        {
            if (settings.ExpeditionF6 == useF6.Checked)
                return;
            settings.ExpeditionF6 = useF6.Checked;
            if (!saveSettings())
            {
                settings.ExpeditionF6 = !useF6.Checked;
                useF6.Checked = settings.ExpeditionF6;
                status.Text = "Could not save the shortcut setting.";
                return;
            }
            SetShortcut(useF6.Checked ? "F6" : "Ctrl+Alt+F6");
            if (ShortcutChanged != null)
                ShortcutChanged();
        };
        var tradeGems = new CheckBox
        {
            Text = "Use Trade for gems", AutoSize = true, Checked = settings.ExpeditionTradeGems,
            AccessibleDescription = "Allow official Trade lookups for gems missing prices in an F6 Expedition scan."
        };
        tradeGems.CheckedChanged += delegate
        {
            if (settings.ExpeditionTradeGems == tradeGems.Checked) return;
            settings.ExpeditionTradeGems = tradeGems.Checked;
            if (!saveSettings())
            {
                settings.ExpeditionTradeGems = !tradeGems.Checked;
                tradeGems.Checked = settings.ExpeditionTradeGems;
                status.Text = "Could not save the gem lookup setting.";
                return;
            }
            status.Text = tradeGems.Checked ? "F6 can check missing Expedition gem prices on PoE2 Trade." :
                "F6 uses bulk prices only. Open trade still works when you need it.";
        };
        var switches = new FlowLayoutPanel { AutoSize = true, WrapContents = false,
            Anchor = AnchorStyles.Right, Margin = Padding.Empty };
        switches.Controls.Add(tradeGems);
        switches.Controls.Add(useF6);
        layout.Controls.Add(switches, 1, 0);
        layout.Controls.Add(shortcut, 0, 1);
        layout.SetColumnSpan(shortcut, 2);
        heading.Font = new Font("Segoe UI", 12, FontStyle.Bold);
        layout.Controls.Add(heading, 0, 2);
        legend.AutoSize = true;
        legend.TextAlign = ContentAlignment.MiddleRight;
        layout.Controls.Add(legend, 1, 2);
        ConfigureGrid();
        layout.Controls.Add(grid, 0, 3);
        layout.SetColumnSpan(grid, 2);

        layout.Controls.Add(reward, 0, 4);
        trade.Text = "Open trade";
        trade.FlatStyle = FlatStyle.Flat;
        trade.BackColor = Color.FromArgb(33, 44, 63);
        trade.FlatAppearance.BorderColor = Color.FromArgb(73, 94, 123);
        trade.Anchor = AnchorStyles.Right;
        trade.Size = new Size(116, 31);
        trade.Click += delegate { OpenTrade(); };
        layout.Controls.Add(trade, 1, 4);
        layout.Controls.Add(status, 0, 5);
        layout.SetColumnSpan(status, 2);
        var minimum = new NumericUpDown { Width = 88, DecimalPlaces = 1, Minimum = 0, Maximum = 1000000,
            Value = Math.Max(0, Math.Min(1000000, settings.RitualHighlightEx)), ForeColor = Ink, BackColor = Well,
            AccessibleName = "Ritual and vendor highlight threshold in Exalted Orbs", Margin = new Padding(3, 6, 3, 0) };
        var options = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        options.Controls.Add(new Label { Text = "Ritual and vendor highlights from", AutoSize = true, ForeColor = Ink,
            Margin = new Padding(2, 9, 4, 0) });
        options.Controls.Add(minimum);
        options.Controls.Add(new Label { Text = "ex per stack    ·    0 for best only", AutoSize = true, ForeColor = Muted,
            Margin = new Padding(5, 9, 0, 0) });
        layout.Controls.Add(options, 0, 6);
        layout.SetColumnSpan(options, 2);
        minimum.ValueChanged += delegate
        {
            decimal before = settings.RitualHighlightEx;
            if (before == minimum.Value) return;
            settings.RitualHighlightEx = minimum.Value;
            if (!saveSettings())
            {
                settings.RitualHighlightEx = before;
                minimum.Value = before;
                status.Text = "Could not save the highlight threshold.";
            }
        };
        Controls.Add(layout);
        SetShortcut(settings.ExpeditionF6 ? "F6" : "Ctrl+Alt+F6");
        SetLeague(settings.League);
    }

    private static Label Caption(string text, Color color)
    {
        return new Label { Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = color, UseMnemonic = false, AutoEllipsis = true };
    }

    private void ConfigureGrid()
    {
        grid.Dock = DockStyle.Fill;
        grid.AccessibleName = "Items at the last scan";
        grid.ReadOnly = true;
        grid.MultiSelect = grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = grid.AllowUserToResizeRows = false;
        grid.RowHeadersVisible = grid.EnableHeadersVisualStyles = false;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.BorderStyle = BorderStyle.None;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.BackgroundColor = grid.DefaultCellStyle.BackColor = Well;
        grid.GridColor = Color.FromArgb(45, 55, 72);
        grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(48, 70, 98);
        grid.DefaultCellStyle.ForeColor = grid.DefaultCellStyle.SelectionForeColor = Ink;
        grid.ColumnHeadersDefaultCellStyle.BackColor = grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(37, 48, 64);
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Ink;
        grid.ColumnHeadersHeight = 30;
        grid.RowTemplate.Height = 26;
        grid.Columns.Add("reward", "Reward");
        grid.Columns.Add("quantity", "Qty");
        grid.Columns.Add("total", "Stack total");
        grid.Columns.Add("status", "Status");
        grid.Columns.Add("source", "Source");
        grid.Columns.Add("checked", "Checked");
        int[] widths = { 37, 6, 16, 13, 15, 13 };
        foreach (DataGridViewColumn column in grid.Columns)
        {
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
            column.FillWeight = widths[column.Index];
        }
        grid.Columns["quantity"].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        grid.Columns["quantity"].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        grid.CurrentCellChanged += delegate { SelectReward(); };
        grid.Paint += delegate(object sender, PaintEventArgs e)
        {
            if (grid.Rows.Count != 0)
                return;
            var area = grid.ClientRectangle;
            area.Y += grid.ColumnHeadersHeight;
            area.Height -= grid.ColumnHeadersHeight;
            TextRenderer.DrawText(e.Graphics, "Your next scan will show each item and its stack value here.",
                grid.Font, area, Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        };
    }

    public void SetShortcut(string text)
    {
        scanKeys = text;
        RefreshShortcut();
    }

    internal void ShowScanState(string message)
    {
        // Keep the last outcome available after the game overlay closes,
        // independently of the last successful results in the table.
        scanState = DateTime.Now.ToString("HH:mm:ss") + "   ·   " + message;
        RefreshShortcut();
    }

    private void RefreshShortcut()
    {
        shortcut.Text = scanKeys == "Unavailable"
            ? "Shortcut unavailable. Free F6 or Ctrl+Alt+F6 in other apps, then refocus PoE2."
            : String.IsNullOrEmpty(scanState) ? "Press " + scanKeys + " for vendors, Ritual, Runeshapes, stash or loot."
            : scanKeys + "   ·   " + scanState;
    }

    public void SetLeague(string value)
    {
        value = (value ?? "").Trim();
        if (String.Equals(league, value, StringComparison.OrdinalIgnoreCase))
            return;
        league = value;
        lastScan = null;
        vendor = false;
        ground = null;
        stashKind = null;
        grid.Columns["reward"].HeaderText = "Reward";
        leagueLabel.Text = "Rewards & stash   /   " + (league.Length == 0 ? "Current trade league" : league);
        leagueLabel.UseMnemonic = false;
        heading.Text = "Last scan";
        legend.Text = "";
        grid.Rows.Clear();
        SelectReward();
    }

    public void SetResults(string value, ExpeditionResult[] rows, StashGrid stash = null, GroundLoot loot = null,
        bool vendorItems = false)
    {
        SetLeague(value);
        vendor = vendorItems;
        stashKind = stash == null ? null : stash.Kind;
        ground = loot;
        lastScan = rows ?? new ExpeditionResult[0];
        scan = DateTime.Now;
        bool ritual = !vendor && stash == null && loot == null && lastScan.Length > 0 && lastScan[0].Row.Ritual != null;
        ShowScanState(vendor || ritual ? (vendor ? "Vendor" : "Ritual") + " · " +
            lastScan.Length + " items found" : "Scan complete");
        RenderScan();
    }

    internal bool RefreshAge()
    {
        if (lastScan == null || !ExpeditionPricing.Expire(lastScan, DateTime.UtcNow))
            return false;
        int selected = grid.CurrentRow == null ? -1 : grid.CurrentRow.Index;
        RenderScan();
        if (selected >= 0 && selected < grid.Rows.Count)
            grid.CurrentCell = grid.Rows[selected].Cells[0];
        return true;
    }

    private void RenderScan()
    {
        grid.Rows.Clear();
        bool ritual = lastScan.Length > 0 && lastScan[0].Row.Ritual != null;
        heading.Text = lastScan.Length == 0 && !vendor ? "Last scan" :
            (vendor ? "Vendor" : ritual ? "Ritual" : "Expedition") + "   ·   " + scan.ToString("d MMM   HH:mm:ss");
        legend.Text = lastScan.Any(r => r.Best && !r.Stale) ? "★ Highest fresh value" : "";
        grid.Columns["reward"].HeaderText = vendor ? "Vendor item" : stashKind == "Gem" ? "Visible gem" :
            stashKind != null ? "Stored item" : "Reward";
        if (vendor)
        {
            int priced = lastScan.Count(r => r.Total.HasValue && !r.Stale);
            legend.Text = priced + "/" + lastScan.Length + " priced   ·   Cost excluded";
            legend.ForeColor = priced == lastScan.Length ? Accent : Warning;
        }
        else if (ground != null)
        {
            grid.Columns["reward"].HeaderText = "Ground loot";
            var amount = new StashValue(lastScan);
            heading.Text = lastScan.Length == 0 ? "No priced drops" : "Loot subtotal   ·   " + amount.Display;
            legend.Text = (ground.Gold>0 ? ground.Gold.ToString("N0")+" gold   ·   " : "") +
                amount.Priced.Length + "/" + amount.Stacks + " stacks";
            legend.ForeColor = amount.Partial ? Warning : Accent;
        }
        else if (stashKind != null)
        {
            var amount = new StashValue(lastScan);
            bool gems = stashKind == "Gem";
            heading.Text = (gems ? "Visible gems" : stashKind + (amount.Partial ? " subtotal" : " stash")) + "   ·   " + amount.Display;
            legend.Text = (gems ? "" : amount.Quantity + " items   ·   ") + amount.Priced.Length + "/" + amount.Stacks +
                (gems ? " visible gems priced" : " stacks");
            legend.ForeColor = amount.Partial ? Warning : Accent;
        }
        else
        {
            legend.ForeColor = Accent;
            if (!ritual && lastScan.Length != 0)
            {
                int fresh = lastScan.Count(r => r.Total.HasValue && !r.Stale && r.Sellers != 1);
                int read = lastScan.Count(r => !Unreadable(r));
                legend.Text = read + " read   ·   " + fresh + " fresh totals" +
                    (lastScan.Any(r => r.Best) ? "   ·   ★ Top" : "");
            }
        }
        var sorted = ritual ? lastScan.OrderByDescending(r => !r.Stale && r.Total.HasValue)
            .ThenByDescending(r => r.Total).ToArray() : lastScan;
        foreach (var result in sorted)
        {
            RitualItem item = result.Row.Ritual;
            bool unreadable = Unreadable(result);
            bool quoted = result.Total.HasValue || (result.UnitOnly && result.UnitPrice.HasValue);
            bool best = result.Best && result.Total.HasValue && !result.Stale;
            string state = item != null && item.Verify ? "Ctrl+C" : unreadable ? "Text unclear" : result.Stale ? "STALE" :
                vendor && item != null && item.Unpriced ? "Inspect" :
                !quoted ? result.Lookup ?? "No price" : result.UnitOnly ? "Per unit" :
                result.Sellers == 1 ? "One ask" : result.Sellers > 1 ? "Listed"
                : result.Source == "Exchange unit" ? "Fixed" : "Fresh";
            DateTime? check = result.CheckedUtc.HasValue ? result.CheckedUtc.Value.ToLocalTime() : (DateTime?)null;
            string time = check.HasValue ? check.Value.ToString(check.Value.Date == scan.Date ? "HH:mm:ss" : "d MMM HH:mm") : "—";
            string label = item == null ? result.Name : item.Slot + "   " + result.Name;
            int index = grid.Rows.Add(String.IsNullOrWhiteSpace(label) ? "Unreadable reward" : label,
                unreadable ? "—" : result.UnitOnly ? "?" : result.Quantity.ToString(),
                result.Total.HasValue ? FormatPrice(result.Total.Value) + (best ? "  ★" : "") :
                quoted ? FormatPrice(result.UnitPrice.Value) + "/ea" : "—",
                state, quoted ? result.Source : "—", time);
            var row = grid.Rows[index];
            row.Tag = result;
            if (check.HasValue)
                row.Cells["checked"].ToolTipText = check.Value.ToString("G") + " local time";
            Color color = result.Stale ? Warning : best ? Accent : quoted ? Ink : Muted;
            row.DefaultCellStyle.ForeColor = row.DefaultCellStyle.SelectionForeColor = color;
        }
        SelectReward();
    }

    private static bool Unreadable(ExpeditionResult result)
    {
        return result.Source == "Unreadable" || String.IsNullOrWhiteSpace(result.Name) ||
            (result.Quantity <= 0 && !result.UnitOnly);
    }

    private static string FormatPrice(decimal price)
    {
        return price < .0001m ? "<0.0001 ex" : price.ToString("0.####") + " ex";
    }

    private ExpeditionResult SelectedReward
    {
        get { return grid.CurrentRow == null ? null : grid.CurrentRow.Tag as ExpeditionResult; }
    }

    private void SelectReward()
    {
        var result = SelectedReward;
        trade.Enabled = result != null && !Unreadable(result) && !String.IsNullOrEmpty(league) &&
            (result.Row.Ritual == null || !result.Row.Ritual.Verify);
        var item = result == null ? null : result.Row.Ritual;
        reward.Text = result == null ? "" : item != null ? item.Slot + "   " + result.Name +
            (ground != null ? "   ·   Ground label" : item.Confirmed ? "   ·   Copied" : item.Verify ? "" : "   ·   Icon match") :
            Unreadable(result) ? "Unreadable reward" : result.Name;
        status.ForeColor = Muted;
        if (result == null)
            status.Text = vendor ? "Keep the stock visible. Hover an item and press Ctrl+C to add it." :
                ground != null ? "No priced stacks. Gold is separate and gear needs inspection." :
                "Prices reflect the last scan. Scan again to refresh them.";
        else if (item != null && item.Verify)
            status.Text = "While the overlay is open, hover this item in PoE2 and press Ctrl+C.";
        else if (Unreadable(result))
            status.Text = "The name or quantity was unclear after automatic checks. This row is excluded.";
        else if (result.Stale)
        {
            status.ForeColor = Warning;
            status.Text = "Stale price excluded from the comparison. Scan again or check trade listings.";
        }
        else if (result.UnitOnly)
            status.Text = "The pile count is hidden. Only the unit price of Verisium can be checked.";
        else if (result.Sellers > 0)
        {
            string scope = result.GemLevel.HasValue ? "Level " + result.GemLevel :
                result.GemKind == "Support" ? "Support" : "Any level";
            status.Text = scope + "   ·   " + (result.Sellers == 1 ? "One seller only. Excluded from ranking." :
                result.Sellers + " sellers   ·   " + (result.Sellers == 2 ? "Lowest ask" : "Second-lowest ask") + ".");
        }
        else if (result.Lookup != null)
            status.Text = result.Lookup == "No asks" ? "No matching, priced listings were returned." :
                result.Lookup + ". The gem was excluded from the comparison.";
        else if (result.GemKind != null && !result.Total.HasValue)
            status.Text = "No exact gem quote. Trade shows " + (result.GemLevel.HasValue ?
                "level " + result.GemLevel + " only" : "all levels") + ", lowest asking prices first.";
        else if (vendor && item != null && item.Unpriced)
            status.Text = "This item needs individual evaluation. Open trade to compare the base and rarity.";
        else if (!result.Total.HasValue)
            status.Text = "No market quote for this item. Open trade to check listings.";
        else if (vendor)
            status.Text = "Market estimate before vendor cost. Actual rolls can change the price.";
        else
            status.Text = FormatPrice(result.Total.Value / result.Quantity) + " per item at scan time. Scan again to refresh prices.";
    }

    private void OpenTrade()
    {
        var result = SelectedReward;
        string url = TradeLink(result, league);
        if (url == null) return;
        try
        {
            using (Process browser = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { }
            status.Text = "Opened official trade for " + result.PriceName + (result.GemKind != null &&
                !result.GemLevel.HasValue ? " (all levels)." : ".");
        }
        catch (Win32Exception) { status.Text = "Windows could not open your browser."; }
        catch (InvalidOperationException) { status.Text = "Windows could not open your browser."; }
    }

    internal static string TradeLink(ExpeditionResult result, string league)
    {
        if (result == null || Unreadable(result) || String.IsNullOrWhiteSpace(league)) return null;
        string term = Regex.Replace(result.PriceName.Trim(), @"\s*\(?\bLevel\s+\d+\)?$", "", RegexOptions.IgnoreCase).Trim();
        if (term.Length == 0) return null;
        var item = result.Row.Ritual;
        if (item != null)
        {
            if (item.Verify) return null;
            return String.IsNullOrEmpty(item.BaseType) ? PriceCheckPanel.MakeTradeUrl(term, null, item.CopiedRarity, league) :
                PriceCheckPanel.MakeTradeUrl(item.BaseType, term, "Unique", league);
        }

        // This is the trade website's share link, opened only on user input.
        // A specific gem level must constrain both ends of the range.
        string body = RuneshapeMarket.SearchBody(term, result.GemLevel, result.GemKind != null);
        return "https://www.pathofexile.com/trade2/search/poe2/" + Uri.EscapeDataString(league) +
            "?q=" + Uri.EscapeDataString(body);
    }

}
