using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed class Poe2ClipboardItem
{
    public string Name { get; private set; }
    public string BaseType { get; private set; }
    public string ItemClass { get; private set; }
    public string Rarity { get; private set; }
    public string ItemLevel { get; private set; }
    public string Quality { get; private set; }
    public int StackCount { get; private set; }
    internal bool HasStackSize { get; private set; }
    public int? GemLevel { get; private set; }
    public string[] Flags { get; private set; }
    public string RawText { get; private set; }

    public bool IsUnique { get { return Rarity.Equals("Unique", StringComparison.OrdinalIgnoreCase); } }
    public bool IsUncutGem { get { return BaseType.StartsWith("Uncut ", StringComparison.OrdinalIgnoreCase); } }
    public bool HasUnidentifiedFlag { get { return Flags.Contains("Unidentified", StringComparer.OrdinalIgnoreCase); } }
    public bool HasCorruptionFlag { get { return Flags.Contains("Corrupted", StringComparer.OrdinalIgnoreCase); } }
    public bool HasMarketEstimate
    {
        get
        {
            return !HasUnidentifiedFlag &&
                (IsUnique && !HasCorruptionFlag && !Flags.Contains("Mirrored", StringComparer.OrdinalIgnoreCase)
                || IsUncutGem && GemLevel.HasValue
                || Rarity.Equals("Currency", StringComparison.OrdinalIgnoreCase)
                || ItemClass.Equals("Currency", StringComparison.OrdinalIgnoreCase));
        }
    }

    public string SearchTerm { get { return IsUnique && !HasUnidentifiedFlag ? Name : BaseType; } }

    internal static bool TryParse(string text, out Poe2ClipboardItem item)
    {
        item = null;
        if (string.IsNullOrWhiteSpace(text) || text.Length > 65536)
            return false;
        string[] lines = text.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        int lineIndex = 0;
        while (lineIndex < lines.Length && string.IsNullOrWhiteSpace(lines[lineIndex]))
            lineIndex++;
        if (lineIndex == lines.Length)
            return false;

        string itemClass = ReadProperty(lines[lineIndex], "Item Class");
        if (itemClass.Length > 0)
            lineIndex++;
        if (lineIndex >= lines.Length)
            return false;
        string rarity = ReadProperty(lines[lineIndex], "Rarity");
        if (rarity.Length == 0)
            return false;

        var heading = new List<string>();
        for (lineIndex++; lineIndex < lines.Length && !IsDivider(lines[lineIndex]); lineIndex++)
        {
            string headingLine = lines[lineIndex].Trim();
            if (headingLine.Length > 0)
                heading.Add(headingLine);
        }
        if (heading.Count < 1 || heading.Count > 2 || heading.Any(line => line.Length > 140) ||
            (itemClass.Length == 0 && lineIndex == lines.Length))
            return false;

        var parsed = new Poe2ClipboardItem
        {
            ItemClass = itemClass,
            Rarity = rarity,
            Name = heading[0],
            BaseType = heading[heading.Count - 1],
            ItemLevel = "",
            Quality = "",
            StackCount = 1,
            RawText = text
        };
        var flags = new List<string>();
        for (; lineIndex < lines.Length; lineIndex++)
        {
            string value = lines[lineIndex].Trim();
            if (value == "Unidentified" || value == "Corrupted" || value == "Mirrored" ||
                value == "Unmodifiable" || value == "Fractured")
            {
                if (!flags.Contains(value))
                    flags.Add(value);
                continue;
            }
            string itemLevel = ReadProperty(value, "Item Level");
            string quality = ReadProperty(value, "Quality");
            string level = ReadProperty(value, "Level");
            string stack = ReadProperty(value, "Stack Size");
            int numeric;
            if (itemLevel.Length > 0 && parsed.ItemLevel.Length == 0)
                parsed.ItemLevel = itemLevel;
            if (quality.Length > 0 && parsed.Quality.Length == 0)
                parsed.Quality = quality;
            if (parsed.IsUncutGem && !parsed.GemLevel.HasValue && TryReadNumber(level, out numeric) && numeric >= 1)
                parsed.GemLevel = numeric;
            if (stack.Length > 0 && int.TryParse(stack.Split('/')[0].Trim(),NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture,out numeric) && numeric >= 1)
            {
                parsed.StackCount = numeric;
                parsed.HasStackSize = true;
            }
        }
        if (parsed.IsUncutGem)
            parsed.ReadLevelSuffix();
        parsed.Flags = flags.ToArray();
        item = parsed;
        return true;
    }

    private void ReadLevelSuffix()
    {
        int marker = BaseType.IndexOf(" (Level ", StringComparison.OrdinalIgnoreCase);
        if (marker < 0)
            marker = BaseType.IndexOf(" Level ", StringComparison.OrdinalIgnoreCase);
        if (marker < 0)
            return;
        int digit = BaseType.IndexOf("Level ", marker, StringComparison.OrdinalIgnoreCase) + 6;
        int level;
        if (!TryReadNumber(BaseType.Substring(digit), out level) || level < 1)
            return;
        GemLevel = level;
        bool headingMatches = Name == BaseType;
        BaseType = BaseType.Substring(0, marker);
        if (headingMatches)
            Name = BaseType;
    }

    private static bool IsDivider(string text)
    {
        text = text.Trim();
        return text.Length >= 3 && text.All(c => c == '-');
    }

    private static string ReadProperty(string text, string property)
    {
        text = text.Trim();
        string key = property + ":";
        return text.StartsWith(key, StringComparison.OrdinalIgnoreCase) ? text.Substring(key.Length).Trim() : "";
    }

    private static bool TryReadNumber(string text, out int number)
    {
        int end = 0;
        while (end < text.Length && text[end] >= '0' && text[end] <= '9')
            end++;
        return int.TryParse(text.Substring(0, end), NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }
}

internal sealed class PriceCheckPanel : UserControl
{
    private const string CurrentLeague = "Current trade league";
    private static readonly Color Surface = DeskTheme.Surface;
    private static readonly Color Well = DeskTheme.Canvas;
    private static readonly Color TextColor = DeskTheme.Ink;
    private static readonly Color Muted = DeskTheme.Muted;
    private static readonly Color Accent = DeskTheme.Mint;
    private readonly ScoutMarket market;
    private readonly ComboBox leaguePicker;
    private readonly Button openTrade;
    private readonly Button copyTerm;
    private readonly Label heading;
    private readonly Label summary;
    private readonly Label price;
    private readonly Label status;
    private readonly TextBox details;
    private readonly Label empty;
    private string committedLeague = "";
    private MarketLeague[] knownLeagues = new MarketLeague[0];
    private string tradeLeague;
    private Poe2ClipboardItem item;
    private CancellationTokenSource lookup;

    public event EventHandler LeagueChanged;

    public string League
    {
        get
        {
            string value = leaguePicker.Text.Trim();
            return value.Equals(CurrentLeague, StringComparison.OrdinalIgnoreCase) ? "" : value;
        }
        set
        {
            string text = string.IsNullOrWhiteSpace(value) ? CurrentLeague : value.Trim();
            leaguePicker.Text = text;
            bool changed = !string.Equals(committedLeague, League, StringComparison.OrdinalIgnoreCase);
            committedLeague = League;
            if (changed)
                InvalidatePrice();
        }
    }

    public PriceCheckPanel(ScoutMarket market)
    {
        this.market = market;
        Disposed += delegate { CancelLookup(); };
        BackColor = Surface;
        ForeColor = TextColor;
        Font = new Font("Segoe UI", 10F);

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 7,
            Dock = DockStyle.Fill,
            Padding = new Padding(15, 11, 15, 12)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int row = 0; row < 5; row++)
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);

        Label instruction = MakeLabel("Hover an item in PoE2 and press Ctrl+C. Use Ctrl+Alt+P to check its price from the game.", Muted);
        instruction.Margin = new Padding(0, 0, 0, 12);
        layout.Controls.Add(instruction, 0, 0);

        FlowLayoutPanel actions = MakeRow();
        var read = MakeButton("Read copied item");
        read.Click += delegate { ReadClipboardItem(); };
        read.Primary = true;
        read.Glyph = "\uE77F";
        actions.Controls.Add(read);
        Label leagueLabel = MakeLabel("League", Muted);
        leagueLabel.Margin = new Padding(8, 9, 5, 0);
        actions.Controls.Add(leagueLabel);
        leaguePicker = new DeskCombo
        {
            DropDownStyle = ComboBoxStyle.DropDown,
            BackColor = Well,
            ForeColor = TextColor,
            Width = 210,
            MaxLength = 80,
            Margin = new Padding(0, 4, 0, 3),
            AccessibleName = "Trade league"
        };
        leaguePicker.Items.AddRange(new object[] { CurrentLeague, "Standard", "Hardcore" });
        leaguePicker.Text = CurrentLeague;
        leaguePicker.SelectionChangeCommitted += delegate { BeginInvoke((Action)CommitLeague); };
        leaguePicker.Leave += delegate { CommitLeague(); };
        leaguePicker.KeyDown += delegate(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
                return;
            CommitLeague();
            e.SuppressKeyPress = true;
        };
        actions.Controls.Add(leaguePicker);
        layout.Controls.Add(actions, 0, 1);

        heading = MakeLabel("", TextColor);
        heading.Margin = new Padding(0, 8, 0, 4);
        heading.Font = new Font("Segoe UI Semibold", 15F);
        layout.Controls.Add(heading, 0, 2);
        summary = MakeLabel("", Muted);
        layout.Controls.Add(summary, 0, 3);
        price = MakeLabel("", Accent);
        price.Font = new Font(Font.FontFamily, 12F, FontStyle.Bold);
        layout.Controls.Add(price, 0, 4);
        details = new TextBox
        {
            AccessibleName = "Copied item details",
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Well,
            ForeColor = TextColor,
            BorderStyle = BorderStyle.None,
            TabStop = true,
            Margin = new Padding(0, 2, 0, 6)
        };
        DeskTheme.Dark(details);
        var frame = new DeskCard(true) { Dock = DockStyle.Fill, Margin = new Padding(0, 7, 0, 12) };
        empty = new Label { Text = "No item loaded", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Muted, Font = new Font("Segoe UI Semibold", 13) };
        frame.Controls.Add(details);
        frame.Controls.Add(empty);
        DisplayItem(false);
        layout.Controls.Add(frame, 0, 5);

        var footer = new TableLayoutPanel { ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill, AutoSize = true };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        FlowLayoutPanel tradeActions = MakeRow();
        openTrade = MakeButton("Open official trade");
        openTrade.Enabled = false;
        openTrade.Click += delegate { OpenTrade(); };
        tradeActions.Controls.Add(openTrade);
        copyTerm = MakeButton("Copy search term");
        copyTerm.Enabled = false;
        copyTerm.Click += delegate { CopySearchTerm(); };
        tradeActions.Controls.Add(copyTerm);
        footer.Controls.Add(tradeActions, 0, 0);
        status = MakeLabel("For rare gear, compare matching modifiers in PoE2's Market.", Muted);
        footer.Controls.Add(status, 0, 1);
        layout.Controls.Add(footer, 0, 6);
        Resize += delegate { ConstrainLabels(instruction); };
        ConstrainLabels(instruction);
    }

    public void ReadClipboardItem()
    {
        Poe2ClipboardItem parsed;
        try
        {
            if (!Poe2ClipboardItem.TryParse(Clipboard.GetText(TextDataFormat.UnicodeText), out parsed))
            {
                DebugLog.Write("Price check", "No recognizable copied item. Hover an item and press Ctrl+C first.");
                ClearItem("No PoE2 item found. Hover an item and press Ctrl+C before reading it here.");
                return;
            }
        }
        catch (ExternalException ex)
        {
            DebugLog.Error("Price check", "Clipboard read failed.", ex);
            ClearItem("The clipboard is busy. Try Read copied item again.");
            return;
        }
        ShowItem(parsed);
    }

    internal void ShowItem(Poe2ClipboardItem parsed)
    {
        item = parsed;
        DisplayItem(true);
        DebugLog.Write("Price check", item.HasMarketEstimate
            ? "Copied item recognized. Checking league and price."
            : "Copied item recognized. This item requires manual trade comparison.");
        tradeLeague = null;
        openTrade.Enabled = true;
        copyTerm.Enabled = true;
        heading.Text = item.Name == item.BaseType ? item.Name : item.Name + " / " + item.BaseType;
        var metadata = new List<string> { item.Rarity };
        if (item.ItemClass.Length > 0)
            metadata.Add(item.ItemClass);
        if (item.ItemLevel.Length > 0)
            metadata.Add("Item level " + item.ItemLevel);
        if (item.Quality.Length > 0)
            metadata.Add(item.Quality + " quality");
        if (item.GemLevel.HasValue)
            metadata.Add("Level " + item.GemLevel.Value.ToString(CultureInfo.CurrentCulture));
        if (item.StackCount > 1)
            metadata.Add("Stack of " + item.StackCount.ToString(CultureInfo.CurrentCulture));
        metadata.AddRange(item.Flags);
        summary.Text = string.Join("  |  ", metadata);
        details.Text = item.RawText.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", Environment.NewLine);
        price.Text = item.HasMarketEstimate ? "Checking POE2 Scout…" : "Compare on the market";
        status.Text = item.HasMarketEstimate
            ? "Looking up the selected league."
            : "For matching rolls, Shift+Alt+click the item in PoE2 to open the Market.";
        UpdateMarketPrice();
    }

    private void ConstrainLabels(Label instruction)
    {
        int maxWidth = Math.Max(100, ClientSize.Width - 38);
        foreach (Label label in new[] { instruction, heading, summary, price, status })
            label.MaximumSize = new Size(maxWidth, 0);
    }

    private static FlowLayoutPanel MakeRow()
    {
        return new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 1, 0, 4)
        };
    }

    private static Label MakeLabel(string text, Color color)
    {
        return new Label
        {
            Text = text,
            ForeColor = color,
            AutoSize = true,
            Margin = new Padding(0, 1, 0, 4)
        };
    }

    private static DeskButton MakeButton(string text)
    {
        var button = new DeskButton
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(0, 31),
            ForeColor = TextColor,
            BackColor = DeskTheme.Raised,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(0, 0, 7, 0)
        };
        button.FlatAppearance.BorderColor = DeskTheme.Stroke;
        return button;
    }

    private void DisplayItem(bool loaded)
    {
        empty.Visible = !loaded;
        heading.Visible = summary.Visible = price.Visible = details.Visible = loaded;
    }

    private void ClearItem(string message)
    {
        CancelLookup();
        item = null;
        tradeLeague = null;
        DisplayItem(false);
        details.Clear();
        openTrade.Enabled = false;
        copyTerm.Enabled = false;
        status.Text = message;
    }

    private void CommitLeague()
    {
        string value = League;
        if (value.Equals(committedLeague, StringComparison.OrdinalIgnoreCase))
            return;
        committedLeague = value;
        InvalidatePrice();
        if (LeagueChanged != null)
            LeagueChanged(this, EventArgs.Empty);
    }

    private void InvalidatePrice()
    {
        CancelLookup();
        tradeLeague = null;
        if (item == null) return;
        price.Text = "League changed";
        status.Text = "Read the copied item again to check the new league.";
    }

    internal void CancelLookup()
    {
        if (lookup != null) lookup.Cancel();
    }

    private async void UpdateMarketPrice()
    {
        if (item == null)
            return;
        CancelLookup();
        var request = new CancellationTokenSource();
        lookup = request;
        Poe2ClipboardItem checkedItem = item;
        string chosenLeague = League;
        if (checkedItem.HasMarketEstimate)
        {
            price.Text = "Checking POE2 Scout…";
            status.Text = "Looking up the selected league.";
        }
        try
        {
            MarketLeague[] refreshedLeagues = await market.GetLeagues(request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (!IsCurrentRequest(checkedItem, chosenLeague))
                return;
            UpdateLeagueOptions(refreshedLeagues);
            MarketLeague league = MarketLeague.Pick(refreshedLeagues, chosenLeague);
            if (league == null)
            {
                DebugLog.Write("Price check", "No matching trade league. Available leagues=" + refreshedLeagues.Length);
                if (checkedItem.HasMarketEstimate)
                    price.Text = "Choose a listed trade league";
                status.Text = "POE2 Scout could not find this league.";
                return;
            }
            tradeLeague = league.Value;
            if (!checkedItem.HasMarketEstimate)
                return;
            MarketEstimate estimate = await market.Estimate(league, checkedItem, request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (!IsCurrentRequest(checkedItem, chosenLeague))
                return;
            if (estimate.Item == null)
            {
                DebugLog.Write("Price check", "No single exact price match.");
                price.Text = "No exact estimate";
                status.Text = estimate.Message;
                return;
            }
            string currency = string.IsNullOrWhiteSpace(league.BaseCurrencyText)
                ? "league reference currency" : league.BaseCurrencyText;
            string unitPrice = FormatPrice(estimate.Item.CurrentPrice);
            price.Text = unitPrice + " " + currency + (checkedItem.StackCount > 1 ? " each" : "");
            if (checkedItem.StackCount > 1)
                price.Text += "  |  " + FormatPrice(estimate.Item.CurrentPrice * checkedItem.StackCount) + " for stack";
            status.Text = "POE2 Scout estimate for " + league.Value + "." +
                (checkedItem.IsUnique ? " Compare rolls and sockets before trading." : "");
            DebugLog.Write("Price check", "Estimate displayed.");
        }
        catch (OperationCanceledException)
        {
            DebugLog.Write("Price check", "Lookup cancelled.");
            if (lookup == request && IsCurrentRequest(checkedItem, chosenLeague))
            {
                price.Text = "Lookup cancelled";
                status.Text = "Read the copied item again to retry.";
            }
        }
        catch (IOException)
        {
            DebugLog.Write("Price check", "Scout lookup unavailable.");
            if (IsCurrentRequest(checkedItem, chosenLeague) && checkedItem.HasMarketEstimate)
            {
                price.Text = "Market estimate unavailable";
                status.Text = "POE2 Scout could not be reached. Use the official trade search.";
            }
        }
        finally
        {
            if (lookup == request) lookup = null;
            request.Dispose();
        }
    }

    private void UpdateLeagueOptions(MarketLeague[] newLeagues)
    {
        if (knownLeagues.Select(x => x.Value).SequenceEqual(newLeagues.Select(x => x.Value), StringComparer.OrdinalIgnoreCase))
            return;
        knownLeagues = newLeagues;
        string value = leaguePicker.Text;
        leaguePicker.BeginUpdate();
        leaguePicker.Items.Clear();
        leaguePicker.Items.Add(CurrentLeague);
        leaguePicker.Items.AddRange(newLeagues.Select(league => (object)league.Value).Distinct().ToArray());
        leaguePicker.Text = value;
        leaguePicker.EndUpdate();
    }

    private bool IsCurrentRequest(Poe2ClipboardItem checkedItem, string chosenLeague)
    {
        return !IsDisposed && item == checkedItem && string.Equals(League, chosenLeague, StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatPrice(double value)
    {
        string format = value >= 1 ? "0.##" : value >= 0.0001 ? "0.####" : "0.###E+0";
        return value.ToString(format, CultureInfo.CurrentCulture);
    }

    private void CopySearchTerm()
    {
        if (item == null)
            return;
        try
        {
            Clipboard.SetText(item.SearchTerm, TextDataFormat.UnicodeText);
            status.Text = "Search term copied. Paste it into the trade site's item field.";
        }
        catch (ExternalException) { status.Text = "The clipboard is busy. Try Copy search term again."; }
    }

    private void OpenTrade()
    {
        if (item == null)
            return;
        string league = tradeLeague ?? League;
        string address = MakeTradeUrl(item, league);
        try
        {
            using (Process browser = Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })) { }
            status.Text = string.IsNullOrEmpty(league)
                ? "Select your league in the browser, then use Copy search term."
                : "Opening official trade. Add the item's modifier filters to compare rolls.";
        }
        catch (Win32Exception) { status.Text = "Windows could not open the browser."; }
        catch (InvalidOperationException) { status.Text = "Windows could not open the browser."; }
    }

    internal static string MakeTradeUrl(Poe2ClipboardItem item, string league)
    {
        return MakeTradeUrl(item.BaseType, item.IsUnique && !item.HasUnidentifiedFlag ? item.Name : null, item.Rarity, league);
    }

    internal static string MakeTradeUrl(string baseType, string uniqueName, string itemRarity, string league)
    {
        const string TradeSite = "https://www.pathofexile.com/trade2";
        if (string.IsNullOrEmpty(league))
            return TradeSite;
        var query = new Dictionary<string, object>
        {
            { "status", new { option = "securable" } },
            { "type", baseType },
            { "stats", new[] { new { type = "and", filters = new object[0] } } }
        };
        if (!string.IsNullOrEmpty(uniqueName))
            query.Add("name", uniqueName);
        string rarity = (itemRarity ?? "").ToLowerInvariant();
        if (rarity == "normal" || rarity == "magic" || rarity == "rare" || rarity == "unique")
            query.Add("filters", new { type_filters = new { filters = new { rarity = new { option = rarity } } } });
        // The public trade page accepts the query in its share-link format.
        byte[] json = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(query));
        using (var compressed = new MemoryStream())
        {
            using (var gzip = new GZipStream(compressed, CompressionMode.Compress, true))
                gzip.Write(json, 0, json.Length);
            string token = Convert.ToBase64String(compressed.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return TradeSite + "/search/poe2/" + Uri.EscapeDataString(league) + "/" + token;
        }
    }
}
