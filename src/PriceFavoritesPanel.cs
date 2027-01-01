using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed class PriceFavoritesPanel : UserControl
{
    private const string CurrentLeague = "Current trade league";
    private static readonly Color Surface = DeskTheme.Surface;
    private static readonly Color Well = DeskTheme.Canvas;
    private static readonly Color TextColor = DeskTheme.Ink;
    private static readonly Color Muted = DeskTheme.Muted;
    private static readonly Color Accent = DeskTheme.Mint;

    private readonly ShopSettings settings;
    private readonly Func<bool> saveSettings;
    private readonly ScoutMarket leagues;
    private readonly PriceFavoritesMarket market;
    internal string ResolvedLeague { get { return activeLeague ?? League; } }
    private readonly BasePriceMarket bases = new BasePriceMarket();
    private CancellationTokenSource lookup;
    private readonly Dictionary<PriceFavorite, PriceDisplay> prices = new Dictionary<PriceFavorite, PriceDisplay>();
    private readonly Dictionary<PriceFavorite, string> issues = new Dictionary<PriceFavorite, string>();
    private readonly ComboBox leaguePicker = new DeskCombo();
    private readonly ComboBox kindPicker = new DeskCombo();
    private readonly ComboBox itemPicker = new DeskCombo();
    private readonly DataGridView grid = new DataGridView();
    private readonly Button check;
    private readonly Button refreshAll;
    private readonly Button loadNames;
    private readonly Button remove;
    private readonly Button openTrade;
    private readonly Button openSource;
    private readonly Label details;
    private readonly Label status;
    private PriceFavorite[] choices = new PriceFavorite[0];
    private string[] knownLeagues = new string[0];
    private string leaguePreference;
    private string activeLeague;
    private DateTime nextExpiry = DateTime.MaxValue;
    private bool updatingGrid;
    private bool closing;

    public event EventHandler LeagueChanged;
    internal event Action LeagueResolved;

    public string League
    {
        get { return leaguePreference; }
        set { SetLeague(value, false); }
    }

    public PriceFavoritesPanel(ShopSettings settings, Func<bool> saveSettings, ScoutMarket leagues,
        PriceFavoritesMarket market)
    {
        this.leagues = leagues;
        this.market = market;
        this.settings = settings;
        this.saveSettings = saveSettings;
        Dock = DockStyle.Fill;
        BackColor = Surface;
        ForeColor = TextColor;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(14, 9, 14, 10)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);

        var leagueRow = CreateRow();
        leagueRow.Controls.Add(CreateLabel("League"));
        leaguePicker.Width = 205;
        leaguePicker.MaxLength = 80;
        leaguePicker.AccessibleName = "Price favorites league";
        leaguePicker.Items.AddRange(new object[] { CurrentLeague, "Standard", "Hardcore" });
        leaguePicker.SelectionChangeCommitted += delegate { BeginInvoke((Action)CommitLeague); };
        leaguePicker.Leave += delegate { CommitLeague(); };
        leaguePicker.KeyDown += delegate(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
                return;
            CommitLeague();
            e.SuppressKeyPress = true;
        };
        leagueRow.Controls.Add(leaguePicker);
        refreshAll = CreateButton("Refresh all", delegate { RefreshPrices(null); });
        loadNames = CreateButton("Load item list", delegate { RefreshPrices(null, true); });
        ((DeskButton)refreshAll).Primary = true;
        leagueRow.Controls.Add(refreshAll);
        leagueRow.Controls.Add(loadNames);
        layout.Controls.Add(leagueRow, 0, 0);

        var addRow = CreateRow();
        kindPicker.DropDownStyle = ComboBoxStyle.DropDownList;
        kindPicker.AccessibleName = "Favorite item type";
        kindPicker.Width = 111;
        kindPicker.Items.AddRange(new object[] { "Normal base", "Currency" });
        kindPicker.SelectedIndex = 0;
        kindPicker.SelectedIndexChanged += delegate
        {
            itemPicker.Text = "";
            UpdateChoices();
        };
        itemPicker.Width = 225;
        itemPicker.MaxLength = 140;
        itemPicker.AccessibleName = "Choose or type a base item or currency";
        itemPicker.AutoCompleteMode = AutoCompleteMode.Suggest;
        itemPicker.AutoCompleteSource = AutoCompleteSource.ListItems;
        itemPicker.KeyDown += delegate(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
                return;
            AddFromPicker();
            e.SuppressKeyPress = true;
        };
        addRow.Controls.Add(kindPicker);
        addRow.Controls.Add(itemPicker);
        addRow.Controls.Add(CreateButton("Add favorite", AddFromPicker));
        addRow.Controls.Add(CreateButton("Add copied item", AddCopied));
        layout.Controls.Add(addRow, 0, 1);

        ConfigureGrid();
        layout.Controls.Add(grid, 0, 2);

        var actions = CreateRow();
        check = CreateButton("Price check", delegate { if (Selected != null) RefreshPrices(Selected); });
        openTrade = CreateButton("Open official trade", OpenTrade);
        openSource = CreateButton("Open price source", OpenSource);
        remove = CreateButton("Remove favorite", RemoveSelected);
        actions.Controls.AddRange(new Control[] { check, openTrade, openSource, remove });
        layout.Controls.Add(actions, 0, 3);
        details = CreateLabel("");
        details.Margin = new Padding(0, 2, 0, 3);
        layout.Controls.Add(details, 0, 4);
        status = CreateLabel("");
        status.Margin = new Padding(0, 2, 0, 0);
        layout.Controls.Add(status, 0, 5);
        Resize += delegate
        {
            var available = new Size(Math.Max(100, ClientSize.Width - 34), 0);
            details.MaximumSize = available;
            status.MaximumSize = available;
        };

        SetLeague(settings.League, false);
        UpdateChoices();
        RenderRows(null);
    }

    internal void CancelLookup()
    {
        if (lookup != null) lookup.Cancel();
    }

    private PriceFavorite Selected
    {
        get { return grid.CurrentRow == null ? null : grid.CurrentRow.Tag as PriceFavorite; }
    }

    private void ConfigureGrid()
    {
        grid.Dock = DockStyle.Fill;
        grid.ReadOnly = true;
        grid.MultiSelect = false;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.RowHeadersVisible = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.BackgroundColor = Well;
        grid.GridColor = DeskTheme.Stroke;
        grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(5, 0, 0, 0);
        grid.DefaultCellStyle.Padding = new Padding(5, 0, 0, 0);
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(20, 16, 28);
        DeskTheme.Dark(grid);
        grid.BorderStyle = BorderStyle.None;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.ColumnHeadersHeight = 35;
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersDefaultCellStyle.BackColor = DeskTheme.Raised;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = TextColor;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = DeskTheme.Raised;
        grid.DefaultCellStyle.BackColor = Well;
        grid.DefaultCellStyle.ForeColor = TextColor;
        grid.DefaultCellStyle.SelectionBackColor = DeskTheme.Selection;
        grid.DefaultCellStyle.SelectionForeColor = TextColor;
        grid.RowTemplate.Height = 36;
        grid.AccessibleName = "Price favorites";
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Favorite", FillWeight = 35 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Price per item", FillWeight = 25 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Source", FillWeight = 20 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Checked", FillWeight = 20 });
        foreach (DataGridViewColumn column in grid.Columns)
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
        grid.SelectionChanged += delegate { if (!updatingGrid) ShowSelection(); };
        grid.CellDoubleClick += delegate(object sender, DataGridViewCellEventArgs e)
        {
            if (lookup == null && e.RowIndex >= 0 && Selected != null)
                RefreshPrices(Selected);
        };
    }

    private static FlowLayoutPanel CreateRow()
    {
        return new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 2, 0, 5) };
    }

    private static Label CreateLabel(string text)
    {
        return new Label { Text = text, AutoSize = true, ForeColor = Muted, Margin = new Padding(3, 6, 7, 0) };
    }

    private static Button CreateButton(string text, Action action)
    {
        var button = new DeskButton
        {
            Text = text, AutoSize = true, MinimumSize = new Size(0, 29), FlatStyle = FlatStyle.Flat,
            ForeColor = TextColor, BackColor = DeskTheme.Raised, Margin = new Padding(3, 2, 5, 2)
        };
        button.FlatAppearance.BorderColor = DeskTheme.Stroke;
        button.Click += delegate { action(); };
        return button;
    }

    private void SetLeague(string value, bool notify)
    {
        string next = String.IsNullOrWhiteSpace(value) ? "" : value.Trim();
        leaguePicker.Text = next.Length == 0 ? CurrentLeague : next;
        if (String.Equals(leaguePreference, next, StringComparison.OrdinalIgnoreCase))
            return;
        CancelLookup();
        leaguePreference = next;
        activeLeague = null;
        prices.Clear();
        issues.Clear();
        choices = new PriceFavorite[0];
        UpdateChoices();
        RenderRows(Selected);
        if (notify && LeagueChanged != null)
            LeagueChanged(this, EventArgs.Empty);
        status.Text = "On demand. Use Refresh all to check saved favorites.";
    }

    private void CommitLeague()
    {
        string text = leaguePicker.Text.Trim();
        SetLeague(text.Equals(CurrentLeague, StringComparison.OrdinalIgnoreCase) ? "" : text, true);
    }

    private void UpdateLeagues(MarketLeague[] available)
    {
        string[] names = available.Select(league => league.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (knownLeagues.SequenceEqual(names, StringComparer.OrdinalIgnoreCase))
            return;
        knownLeagues = names;
        string currentText = leaguePicker.Text;
        leaguePicker.BeginUpdate();
        leaguePicker.Items.Clear();
        leaguePicker.Items.Add(CurrentLeague);
        leaguePicker.Items.AddRange(names.Cast<object>().ToArray());
        leaguePicker.Text = currentText;
        leaguePicker.EndUpdate();
    }

    private void UpdateChoices()
    {
        bool currency = kindPicker.SelectedIndex == 1;
        IEnumerable<string> common = currency
            ? new[] { "Chaos Orb", "Divine Orb", "Exalted Orb", "Vaal Orb", "Regal Orb", "Orb of Chance" }
            : PriceFavorite.StarterItems().Select(favorite => favorite.Name);
        var names = choices.Where(favorite => currency ? favorite.Kind == PriceFavoriteKind.Currency :
            favorite.Kind == PriceFavoriteKind.BaseItem && String.Equals(favorite.Rarity, "Normal", StringComparison.OrdinalIgnoreCase))
            .Select(favorite => favorite.Name);
        string userInput = itemPicker.Text;
        itemPicker.BeginUpdate();
        itemPicker.Items.Clear();
        itemPicker.Items.AddRange(common.Concat(names).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase).Cast<object>().ToArray());
        itemPicker.Text = userInput;
        itemPicker.EndUpdate();
    }

    private void AddFromPicker()
    {
        string name = itemPicker.Text.Trim();
        if (name.Length == 0 || name.Any(Char.IsControl))
        {
            status.Text = "Choose an item or enter its exact in-game name.";
            return;
        }
        var favorite = new PriceFavorite { Name = name, Kind = kindPicker.SelectedIndex == 1 ? PriceFavoriteKind.Currency : PriceFavoriteKind.BaseItem };
        AddFavorite(choices.FirstOrDefault(choice => choice.SameIdentity(favorite)) ?? favorite);
    }

    private void AddCopied()
    {
        string text;
        try { text = Clipboard.GetText(TextDataFormat.UnicodeText); }
        catch (ExternalException)
        {
            status.Text = "The clipboard is busy. Try again.";
            return;
        }
        Poe2ClipboardItem item;
        if (!Poe2ClipboardItem.TryParse(text, out item))
        {
            status.Text = "Hover an item in PoE2 and press Ctrl+C, then choose Add copied item.";
            return;
        }
        bool currency = String.Equals(item.Rarity, "Currency", StringComparison.OrdinalIgnoreCase) ||
            String.Equals(item.ItemClass, "Currency", StringComparison.OrdinalIgnoreCase);
        if (!currency && !String.Equals(item.Rarity, "Normal", StringComparison.OrdinalIgnoreCase))
        {
            status.Text = "Copy a Normal item or currency, or type the base name to track the Normal version.";
            return;
        }
        AddFavorite(new PriceFavorite { Name = item.BaseType, Kind = currency ? PriceFavoriteKind.Currency : PriceFavoriteKind.BaseItem });
    }

    private void AddFavorite(PriceFavorite favorite)
    {
        PriceFavorite existing = settings.PriceFavorites.FirstOrDefault(entry => favorite.SameIdentity(entry));
        if (existing != null)
        {
            RenderRows(existing);
            status.Text = existing + " is already saved.";
            return;
        }
        settings.PriceFavorites.Add(favorite);
        if (!saveSettings())
        {
            settings.PriceFavorites.Remove(favorite);
            status.Text = "Poe2 Overlay could not save the favorite.";
            return;
        }
        RenderRows(favorite);
        if (lookup == null) RefreshPrices(favorite);
        else status.Text = "Favorite saved. Select Price check when the current lookup finishes.";
    }

    private void RemoveSelected()
    {
        PriceFavorite favorite = Selected;
        if (favorite == null)
            return;
        int index = settings.PriceFavorites.IndexOf(favorite);
        if (index < 0)
            return;
        settings.PriceFavorites.RemoveAt(index);
        if (!saveSettings())
        {
            settings.PriceFavorites.Insert(index, favorite);
            status.Text = "Poe2 Overlay could not save the change.";
            return;
        }
        prices.Remove(favorite);
        issues.Remove(favorite);
        RenderRows(null);
        status.Text = "Removed " + favorite + ".";
    }

    // Only user actions get here. Checking one item never queues a full refresh
    // or downloads the unrelated item-picker catalogues.
    private async void RefreshPrices(PriceFavorite only, bool namesOnly = false)
    {
        if (closing || lookup != null) return;
        string requestedLeague = League;
        var targets = settings.PriceFavorites.Where(favorite => !namesOnly && Valid(favorite) &&
            (only == null || favorite == only)).ToArray();
        if (!namesOnly && targets.Length == 0) return;
        lookup = new CancellationTokenSource();
        CancellationToken token = lookup.Token;
        ShowSelection();
        status.Text = namesOnly ? "Loading item choices…" :
            (only == null ? "Checking saved favorites…" : "Checking " + only + "…");
        try
        {
            MarketLeague[] available = await leagues.GetLeagues(token);
            token.ThrowIfCancellationRequested();
            UpdateLeagues(available);
            MarketLeague resolved = MarketLeague.Pick(available, requestedLeague);
            if (resolved == null)
            {
                MarkFailed(targets, "No matching market league. Choose a listed league.");
                return;
            }
            if (activeLeague != null && !String.Equals(activeLeague, resolved.Value, StringComparison.OrdinalIgnoreCase))
            {
                prices.Clear();
                issues.Clear();
                choices = new PriceFavorite[0];
                UpdateChoices();
                RenderRows(Selected);
            }
            activeLeague = resolved.Value;
            if (LeagueResolved != null)
                LeagueResolved();
            token.ThrowIfCancellationRequested();
            if (namesOnly)
            {
                var economyCatalog = await market.GetChoicesAsync(activeLeague, token);
                var baseCatalog = await bases.GetChoicesAsync(activeLeague, token);
                token.ThrowIfCancellationRequested();
                choices = economyCatalog.Concat(baseCatalog.Select(name => new PriceFavorite { Name = name })).ToArray();
                UpdateChoices();
                status.Text = choices.Length == 0 ? "Item list unavailable. Type an exact name." :
                    "Loaded " + choices.Length + " item names for " + activeLeague + ".";
                return;
            }
            var baseTargets = targets.Where(favorite => favorite.Kind == PriceFavoriteKind.BaseItem &&
                !PriceFavoritesMarket.IsTablet(favorite)).ToArray();
            var ninjaTargets = targets.Except(baseTargets).ToArray();
            var ninja = await market.CheckAsync(ninjaTargets, activeLeague, token);
            token.ThrowIfCancellationRequested();
            foreach (var entry in ninja)
                ApplyQuote(entry.Key, FromNinja(entry.Value), entry.Value.Detail, entry.Value.IsError);
            foreach (var favorite in baseTargets)
            {
                var quote = await bases.Estimate(activeLeague, favorite.Name, token);
                token.ThrowIfCancellationRequested();
                ApplyQuote(favorite, FromBase(quote), quote.Detail, quote.IsError);
            }
            status.Text = "Checked " + targets.Length + (targets.Length == 1 ? " favorite in " : " favorites in ") + activeLeague + ".";
            RenderRows(Selected);
        }
        catch (OperationCanceledException)
        {
            if (IsCurrent(requestedLeague))
            {
                status.Text = "Lookup cancelled. Use Refresh all to check prices.";
                RenderRows(Selected);
            }
        }
        catch (IOException)
        {
            if (IsCurrent(requestedLeague))
                MarkFailed(targets, "Could not reach the price service. Try again later.");
        }
        finally
        {
            lookup.Dispose();
            lookup = null;
            if (!closing) ShowSelection();
        }
    }

    private bool IsCurrent(string requestedLeague)
    {
        return !closing && String.Equals(League, requestedLeague, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Valid(PriceFavorite favorite)
    {
        return favorite != null && !String.IsNullOrWhiteSpace(favorite.Name);
    }

    private void MarkFailed(IEnumerable<PriceFavorite> targets, string message)
    {
        foreach (PriceFavorite favorite in targets.Where(settings.PriceFavorites.Contains))
            issues[favorite] = message;
        status.Text = message;
        RenderRows(Selected);
    }

    private void ApplyQuote(PriceFavorite favorite, PriceDisplay quote, string message, bool transientError)
    {
        if (!settings.PriceFavorites.Contains(favorite))
            return;
        if (quote == null)
        {
            if (!transientError)
                prices.Remove(favorite);
            issues[favorite] = String.IsNullOrEmpty(message) ? "No comparable price found." : message;
        }
        else
        {
            issues.Remove(favorite);
            prices[favorite] = quote;
        }
    }

    private static PriceDisplay FromNinja(FavoritePriceQuote quote)
    {
        if (!quote.ChaosValue.HasValue && !quote.ExaltedValue.HasValue)
            return null;
        string chaos = quote.ChaosValue.HasValue ? Amount(quote.ChaosValue.Value) + " c" : null;
        string exalt = quote.ExaltedValue.HasValue ? Amount(quote.ExaltedValue.Value) + " ex" : null;
        string detail = quote.Detail + (quote.Count.HasValue
            ? " based on " + quote.Count.Value.ToString("N0", CultureInfo.CurrentCulture) + " listings" : "") + ".";
        if (quote.SourceUpdatedUtc.HasValue)
            detail += " Source updated " + quote.SourceUpdatedUtc.Value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) + ".";
        return new PriceDisplay
        {
            Price = String.Join(" / ", new[] { chaos, exalt }.Where(value => value != null)),
            Source = quote.Source, SourceUrl = quote.SourceUrl, CheckTime = quote.RetrievedUtc,
            Expires = quote.ExpiresUtc,
            Detail = detail
        };
    }

    private static PriceDisplay FromBase(BasePriceQuote quote)
    {
        if (!quote.Price.HasValue)
            return null;
        return new PriceDisplay
        {
            Price = Amount(quote.Price.Value) + (quote.Currency == "Exalted Orb" ? " ex" : " " + quote.Currency),
            Source = quote.Source, SourceUrl = quote.SourceUrl, CheckTime = quote.RetrievedUtc,
            Expires = quote.RetrievedUtc.AddMinutes(10),
            Detail = quote.Detail + (quote.SnapshotUtc.HasValue
                ? " Snapshot " + quote.SnapshotUtc.Value.ToString("MMM d, yyyy", CultureInfo.CurrentCulture) + "." : "")
        };
    }

    private static string Amount(decimal price)
    {
        return price.ToString(price >= 1 ? "0.##" : "0.####", CultureInfo.CurrentCulture);
    }

    // Manual quotes age locally. Never schedule a request to replace one.
    internal void RefreshAge()
    {
        if (Visible && DateTime.UtcNow >= nextExpiry) RenderRows(Selected);
    }

    private void RenderRows(PriceFavorite selected)
    {
        updatingGrid = true;
        DateTime now = DateTime.UtcNow;
        nextExpiry = DateTime.MaxValue;
        grid.Rows.Clear();
        DataGridViewRow selection = null;
        foreach (PriceFavorite favorite in settings.PriceFavorites.Where(Valid))
        {
            PriceDisplay quote;
            prices.TryGetValue(favorite, out quote);
            bool hasIssue = issues.ContainsKey(favorite);
            bool stale = quote != null && (hasIssue || quote.Expires <= now || quote.CheckTime > now);
            if (quote != null && !stale && quote.Expires < nextExpiry) nextExpiry = quote.Expires;
            var row = grid.Rows[grid.Rows.Add(favorite.ToString(),
                quote == null ? (hasIssue ? "Unavailable" : "—") : quote.Price,
                quote == null ? "" : quote.Source,
                quote == null ? "" : stale ? "STALE" : quote.CheckTime.ToLocalTime().ToString("t", CultureInfo.CurrentCulture))];
            row.Tag = favorite;
            if (quote != null)
            {
                row.Cells[1].Style.ForeColor = stale ? Muted : Accent;
                row.Cells[3].ToolTipText = quote.CheckTime.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
                if (stale) row.Cells[3].Style.ForeColor = Color.FromArgb(255, 193, 108);
            }
            if (hasIssue)
                row.Cells[3].ToolTipText = issues[favorite];
            if (favorite == selected)
                selection = row;
        }
        if (selection == null && grid.Rows.Count > 0)
            selection = grid.Rows[0];
        if (selection != null)
            grid.CurrentCell = selection.Cells[0];
        updatingGrid = false;
        ShowSelection();
    }

    private void ShowSelection()
    {
        PriceFavorite favorite = Selected;
        check.Enabled = favorite != null && lookup == null;
        refreshAll.Enabled = grid.Rows.Count > 0 && lookup == null;
        loadNames.Enabled = lookup == null;
        openTrade.Enabled = favorite != null;
        remove.Enabled = favorite != null;
        PriceDisplay quote;
        openSource.Enabled = favorite != null && prices.TryGetValue(favorite, out quote) &&
            !String.IsNullOrWhiteSpace(quote.SourceUrl);
        if (favorite == null)
        {
            details.Text = "Add an item by name or copy one from PoE2.";
            return;
        }
        string message;
        bool hasPrice = prices.TryGetValue(favorite, out quote);
        if (issues.TryGetValue(favorite, out message))
            details.Text = hasPrice ? "Showing the previous price. " + message : message;
        else if (hasPrice && (quote.Expires <= DateTime.UtcNow || quote.CheckTime > DateTime.UtcNow))
            details.Text = "Stale estimate. Use Price check to refresh. " + quote.Detail;
        else
            details.Text = hasPrice ? quote.Detail : "Select Price check to load a price for " + favorite + ".";
    }

    private void OpenTrade()
    {
        PriceFavorite favorite = Selected;
        if (favorite == null)
            return;
        string rarity = favorite.Kind == PriceFavoriteKind.BaseItem ? favorite.Rarity : null;
        OpenLink(PriceCheckPanel.MakeTradeUrl(favorite.Name, null, rarity, activeLeague ?? League));
    }

    private void OpenSource()
    {
        PriceDisplay quote;
        if (Selected != null && prices.TryGetValue(Selected, out quote))
            OpenLink(quote.SourceUrl);
    }

    private void OpenLink(string address)
    {
        Uri uri;
        if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps)
            return;
        try
        {
            using (Process browser = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })) { }
        }
        catch (Win32Exception) { status.Text = "Windows could not open the browser."; }
        catch (InvalidOperationException) { status.Text = "Windows could not open the browser."; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !closing)
        {
            closing = true;
            CancelLookup();
        }
        base.Dispose(disposing);
    }

    private sealed class PriceDisplay
    {
        public string Price;
        public string Source;
        public string SourceUrl;
        public string Detail;
        public DateTime CheckTime, Expires;
    }
}
