using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed class HotkeysPanel : UserControl
{
    private static readonly Color Muted = Color.FromArgb(76, 93, 112);
    private readonly ShopSettings settings;
    private readonly Func<bool> save;
    private readonly ComboBox scan = Picker("ScanKey", "Scan stash and rewards");
    private readonly ComboBox verify = Picker("VerifyKey", "Verify scanned slot");
    private readonly ComboBox vendor = Picker("VendorKey", "Vendor filters");
    private readonly ComboBox seller = Picker("SellerKey", "Chat Seller");
    private readonly ComboBox pause = Picker("SellerPauseKey", "Pause or resume Chat Seller");
    private readonly ComboBox trade = Picker("TradeArmKey", "Arm or disarm the linked trade tab");
    private readonly CheckBox tradeLink = new CheckBox
    {
        Name = "TradeLinkEnabled", Text = "Enable local browser link", AutoSize = true, Anchor = AnchorStyles.Left
    };
    private readonly CheckBox showTrade = new CheckBox
    {
        Name = "ShowTradePanel", Text = "Show in-game trade panel", AutoSize = true, Anchor = AnchorStyles.Left
    };
    private readonly Label tradeHint = Note("TradeHint");
    private readonly Label tradeStatus = Note("TradeStatus");
    private readonly CheckBox plainScan = new CheckBox
    {
        Name = "PlainScanKey", AutoSize = true, Anchor = AnchorStyles.Left
    };
    private readonly Label verifyHint = Note("VerifyHint");
    private readonly Label sellerHint = Note("SellerHint");
    private readonly Label shortcutHint = Note("ShortcutHint");
    private bool refreshing;

    public event Action ShortcutsChanged;

    internal HotkeysPanel(ShopSettings settings, Func<bool> save)
    {
        this.settings = settings;
        this.save = save;
        Dock = DockStyle.Fill;
        AutoScroll = true;
        BackColor = Color.FromArgb(247, 248, 251);
        ForeColor = Color.FromArgb(35, 49, 65);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, Padding = new Padding(18, 12, 18, 14)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(layout);
        var heading = Heading("Game hotkeys");
        layout.Controls.Add(heading, 0, 0);
        layout.SetColumnSpan(heading, 2);
        var restore = new Button
        {
            Name = "RestoreDefaults", Text = "Restore defaults", AutoSize = true,
            Padding = new Padding(8, 2, 8, 2), Anchor = AnchorStyles.Right
        };
        restore.Click += delegate
        {
            Apply(OverlayShortcuts.DefaultScan, OverlayShortcuts.DefaultVerify,
                OverlayShortcuts.DefaultVendor, OverlayShortcuts.DefaultSeller, OverlayShortcuts.DefaultSellerPause,
                true, false, true, OverlayShortcuts.DefaultTradeKey, resetTradeBar: true);
        };
        layout.Controls.Add(restore, 2, 0);
        var intro = Note("HotkeysIntro");
        intro.Text = "Changes save automatically. These keys work while PoE2 has focus.";
        intro.Margin = new Padding(3, 1, 3, 9);
        layout.Controls.Add(intro, 0, 1);
        layout.SetColumnSpan(intro, 3);

        verify.Items.Add(OverlayShortcuts.DefaultVerify);
        foreach (Keys key in OverlayShortcuts.FunctionKeys)
        {
            scan.Items.Add(key.ToString());
            verify.Items.Add(key.ToString());
        }
        foreach (string key in OverlayShortcuts.VendorKeys) vendor.Items.Add(key);
        foreach (string key in OverlayShortcuts.SellerKeys) seller.Items.Add(key);
        foreach (string key in OverlayShortcuts.SellerPauseKeys) pause.Items.Add(key);
        foreach (string key in OverlayShortcuts.TradeKeys) trade.Items.Add(key);

        AddRow(layout, 2, "Stash and rewards", scan, plainScan);
        AddRow(layout, 3, "Verify slot", verify, verifyHint);
        var vendorHint = Note("VendorHint");
        vendorHint.Text = "Open the preset list at the vendor search box.";
        AddRow(layout, 4, "Vendor filters", vendor, vendorHint);
        AddRow(layout, 5, "Chat Seller", seller, sellerHint);
        var pauseHint = Note("SellerPauseHint");
        pauseHint.Text = "Pause Chat Seller or resume on the same channel.";
        AddRow(layout, 6, "Pause / resume", pause, pauseHint);
        shortcutHint.Margin = new Padding(3, 9, 3, 6);
        shortcutHint.Padding = new Padding(9, 7, 9, 7);
        shortcutHint.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        layout.Controls.Add(shortcutHint, 0, 7);
        layout.SetColumnSpan(shortcutHint, 3);
        var tradeHeading = Heading("Trade browser");
        layout.Controls.Add(tradeHeading, 0, 8);
        layout.SetColumnSpan(tradeHeading, 2);
        layout.Controls.Add(tradeLink, 2, 8);
        layout.Controls.Add(showTrade, 2, 9);
        AddRow(layout, 10, "Arm / disarm", trade, tradeHint);
        layout.Controls.Add(tradeStatus, 0, 11);
        layout.SetColumnSpan(tradeStatus, 3);
        SetTradeStatus("Enable the link, then connect one compatible trade tab in your browser.");

        var fixedHeading = Heading("Fixed shortcuts");
        layout.Controls.Add(fixedHeading, 0, 12);
        layout.SetColumnSpan(fixedHeading, 3);
        var reference = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, Margin = Padding.Empty
        };
        for (int i = 0; i < 2; i++)
        {
            reference.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            reference.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        }
        AddFixed(reference, "Ctrl+Alt+V", "Open vendor presets");
        AddFixed(reference, "Ctrl+Alt+J", "Retry channel join");
        AddFixed(reference, "Ctrl+Alt+P", "Price copied item");
        AddFixed(reference, "Ctrl+Alt+K", "Skip channel");
        layout.Controls.Add(reference, 0, 13);
        layout.SetColumnSpan(reference, 3);

        RefreshKeys();
        foreach (var picker in new[] { scan, verify, vendor, seller, pause, trade })
            picker.SelectedIndexChanged += ChangeShortcut;
        plainScan.CheckedChanged += ChangeShortcut;
        tradeLink.CheckedChanged += ChangeShortcut;
        showTrade.CheckedChanged += ChangeShortcut;
    }

    internal void SetTradeStatus(string message)
    {
        if (tradeStatus.Text != message) tradeStatus.Text = message;
    }

    private static Label Heading(string text)
    {
        return new Label
        {
            AutoSize = true, Text = text, Font = new Font("Segoe UI", 13F, FontStyle.Bold),
            Anchor = AnchorStyles.Left, Margin = new Padding(2, 6, 3, 6)
        };
    }

    private static Label Note(string name)
    {
        return new Label { Name = name, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Muted };
    }

    private static ComboBox Picker(string name, string description)
    {
        return new ComboBox
        {
            Name = name, AccessibleName = description, DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 137, Anchor = AnchorStyles.Left, Margin = new Padding(13, 6, 12, 6),
            MaxDropDownItems = 12
        };
    }

    private static void AddRow(TableLayoutPanel layout, int row, string text, ComboBox picker, Control hint)
    {
        layout.Controls.Add(new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
        layout.Controls.Add(picker, 1, row);
        layout.Controls.Add(hint, 2, row);
    }

    private static void AddFixed(TableLayoutPanel layout, string key, string action)
    {
        layout.Controls.Add(new Label
        {
            AutoSize = true, Text = key, ForeColor = Color.FromArgb(15, 91, 147), Margin = new Padding(3, 4, 10, 4)
        });
        layout.Controls.Add(new Label { Text = action, AutoSize = true, Margin = new Padding(3, 4, 3, 4) });
    }

    private void RefreshKeys(string warning = null)
    {
        refreshing = true;
        try
        {
            scan.SelectedItem = settings.ScanKey;
            verify.SelectedItem = settings.VerifyKey;
            vendor.SelectedItem = settings.VendorKey;
            seller.SelectedItem = settings.SellerKey;
            pause.SelectedItem = settings.SellerPauseKey;
            tradeLink.Checked = settings.TradeLinkEnabled;
            showTrade.Enabled = settings.TradeLinkEnabled;
            showTrade.Checked = settings.ShowTradePanel;
            trade.Enabled = settings.TradePanelActive;
            trade.SelectedItem = settings.TradeArmKey;
            tradeHint.Text = !settings.TradeLinkEnabled
                ? "Link one compatible trade tab to control Live Search in game."
                : !settings.ShowTradePanel
                ? "Show the panel again to resume the link and restore your shortcut."
                : settings.TradeArmKey == settings.SellerPauseKey
                ? "Chat Seller takes priority during rotations. Pick another key to use both."
                : "Use the in-game panel to control the linked trade tab.";
            plainScan.Text = "Use " + settings.ScanKey + " without Ctrl+Alt";
            plainScan.Checked = settings.ExpeditionF6;
            verifyHint.Text = settings.VerifyKey == OverlayShortcuts.DefaultVerify
                ? "Hover a scanned slot and press Ctrl+C to verify it."
                : settings.VerifyKey + " sends Ctrl+C once over a scanned slot. Ctrl+C still works.";
            sellerHint.Text = "Start a rotation with “Use " + settings.SellerKey + " in PoE2” enabled.";
            string vendorKeys = settings.VendorKey;
            if (!OverlayShortcuts.Modified(vendorKeys))
                vendorKeys += " or " + OverlayShortcuts.Combo + settings.VendorKey;
            shortcutHint.ForeColor = warning == null ? ForeColor : Color.Firebrick;
            shortcutHint.BackColor = warning == null ? Color.FromArgb(232, 240, 248) : Color.FromArgb(255, 237, 234);
            shortcutHint.Text = warning ?? ("Use " + OverlayShortcuts.ScanLabel(settings) +
                " to scan and " + vendorKeys + " for vendor filters.");
        }
        finally { refreshing = false; }
    }

    private void ChangeShortcut(object sender, EventArgs e)
    {
        if (!refreshing)
            Apply((string)scan.SelectedItem, (string)verify.SelectedItem, (string)vendor.SelectedItem,
                (string)seller.SelectedItem, (string)pause.SelectedItem, plainScan.Checked, tradeLink.Checked,
                showTrade.Checked, (string)trade.SelectedItem);
    }

    private void Apply(string scanKey, string verifyKey, string vendorKey, string sellerKey, string pauseKey,
        bool allowPlain, bool linkEnabled, bool showPanel, string tradeKey, bool resetTradeBar = false)
    {
        if (scanKey == null || verifyKey == null || vendorKey == null || sellerKey == null || pauseKey == null || tradeKey == null)
        {
            RefreshKeys();
            return;
        }
        string conflict = OverlayShortcuts.Conflict(scanKey, verifyKey, vendorKey, sellerKey, pauseKey);
        if (conflict != null)
        {
            RefreshKeys(conflict);
            return;
        }
        string oldScan = settings.ScanKey, oldVerify = settings.VerifyKey;
        string oldVendor = settings.VendorKey, oldSeller = settings.SellerKey, oldPause = settings.SellerPauseKey;
        bool oldPlain = settings.ExpeditionF6;
        string oldTrade = settings.TradeArmKey;
        bool oldLink = settings.TradeLinkEnabled;
        bool oldPanel = settings.ShowTradePanel;
        bool oldCollapsed = settings.TradeBarCollapsed;
        // Restarting the link or panel brings the bar back, even if it was hidden in game.
        bool collapsed = oldCollapsed && !resetTradeBar && linkEnabled == oldLink && showPanel == oldPanel;
        if (scanKey == oldScan && verifyKey == oldVerify && vendorKey == oldVendor &&
            sellerKey == oldSeller && pauseKey == oldPause && allowPlain == oldPlain &&
            linkEnabled == oldLink && showPanel == oldPanel && tradeKey == oldTrade && collapsed == oldCollapsed)
        {
            RefreshKeys();
            return;
        }
        settings.ScanKey = scanKey;
        settings.VerifyKey = verifyKey;
        settings.VendorKey = vendorKey;
        settings.SellerKey = sellerKey;
        settings.SellerPauseKey = pauseKey;
        settings.ExpeditionF6 = allowPlain;
        settings.TradeLinkEnabled = linkEnabled;
        settings.ShowTradePanel = showPanel;
        settings.TradeBarCollapsed = collapsed;
        settings.TradeArmKey = tradeKey;
        if (!save())
        {
            settings.ScanKey = oldScan;
            settings.VerifyKey = oldVerify;
            settings.VendorKey = oldVendor;
            settings.SellerKey = oldSeller;
            settings.SellerPauseKey = oldPause;
            settings.ExpeditionF6 = oldPlain;
            settings.TradeLinkEnabled = oldLink;
            settings.ShowTradePanel = oldPanel;
            settings.TradeBarCollapsed = oldCollapsed;
            settings.TradeArmKey = oldTrade;
            RefreshKeys("Could not save shortcuts. Your previous keys are still in use.");
            return;
        }
        RefreshKeys();
        if (ShortcutsChanged != null) ShortcutsChanged();
    }
}
