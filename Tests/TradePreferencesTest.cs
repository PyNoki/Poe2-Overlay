using System;
using System.IO;
using System.Windows.Forms;

internal static class TradePreferencesTest
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        var settings = ShopSettings.CreateDefault();
        Check(!settings.TradeLinkEnabled && settings.ShowTradePanel && !settings.TradePanelActive &&
            !settings.TradeBarCollapsed && settings.TradeArmKey == "Ctrl+Space",
            "The trade link must be opt-in and show the panel when enabled.");
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "<ShopSettings><SellerPauseKey>F8</SellerPauseKey></ShopSettings>");
            settings = ShopSettings.Load(path);
            Check(!settings.TradeLinkEnabled && settings.ShowTradePanel && settings.TradeArmKey == "Ctrl+Space" &&
                !settings.TradeBarCollapsed && settings.SellerPauseKey == "F8",
                "Migration must preserve Chat Seller without enabling the link.");
            File.WriteAllText(path, "<ShopSettings><TradeLinkEnabled>true</TradeLinkEnabled>" +
                "<TradeArmKey> ctrl+shift+f11 </TradeArmKey><SellerPauseKey>F8</SellerPauseKey></ShopSettings>");
            settings = ShopSettings.Load(path);
            Check(settings.TradeLinkEnabled && settings.ShowTradePanel && settings.TradePanelActive &&
                !settings.TradeBarCollapsed && settings.TradeArmKey == "Ctrl+Shift+F11",
                "Existing linked profiles must keep the panel visible after upgrading.");
            settings.TradeBarCollapsed = true;
            settings.Save(path);
            var saved = ShopSettings.Load(path);
            Check(saved.TradeBarCollapsed && saved.TradePanelActive && saved.TradeArmKey == "Ctrl+Shift+F11",
                "Collapsing the bar must survive a restart and keep the link and shortcut active.");
            settings.TradeBarCollapsed = false;
            settings.ShowTradePanel = false;
            settings.Save(path);
            saved = ShopSettings.Load(path);
            Check(saved.TradeLinkEnabled && !saved.ShowTradePanel && !saved.TradePanelActive &&
                !saved.TradeBarCollapsed && saved.TradeArmKey == "Ctrl+Shift+F11" && saved.SellerPauseKey == "F8",
                "Hidden trade panel or shortcuts failed to round trip.");
        }
        finally { File.Delete(path); }
        foreach (string invalid in new[] { null, "", "Space", "F5", "Ctrl+Alt+J", "Ctrl+Shift+F12", "Ctrl+Shift+P" })
            Check(OverlayShortcuts.TradeKey(invalid) == "Ctrl+Space", "Invalid trade shortcut " + invalid);

        int changes = 0;
        bool canSave = true;
        settings = ShopSettings.CreateDefault();
        using (var panel = new HotkeysPanel(settings, () => canSave))
        {
            panel.ShortcutsChanged += delegate { changes++; };
            var link = (CheckBox)panel.Controls.Find("TradeLinkEnabled", true)[0];
            var show = (CheckBox)panel.Controls.Find("ShowTradePanel", true)[0];
            var key = (ComboBox)panel.Controls.Find("TradeArmKey", true)[0];
            var hint = panel.Controls.Find("TradeHint", true)[0];
            var reset = (Button)panel.Controls.Find("RestoreDefaults", true)[0];
            Check(!link.Checked && show.Checked && !show.Enabled && !key.Enabled && (string)key.SelectedItem == "Ctrl+Space" &&
                key.DropDownStyle == ComboBoxStyle.DropDownList && key.Items.Count == 14 &&
                key.Items.Contains("Off") && key.Items.Contains("Ctrl+Shift+Space"), "Trade shortcut defaults.");
            foreach (Keys function in OverlayShortcuts.FunctionKeys)
                Check(key.Items.Contains("Ctrl+Shift+" + function), "Missing trade shortcut for " + function);
            link.Checked = true;
            Check(changes == 1 && settings.TradeLinkEnabled && show.Enabled && key.Enabled && hint.Text.Contains("Chat Seller") &&
                settings.SellerPauseKey == "Ctrl+Space", "Show priority without changing Chat Seller.");
            panel.SetTradeStatus("Connected");
            settings.TradeBarCollapsed = true;
            key.SelectedItem = "Off";
            Check(changes == 2 && settings.TradeLinkEnabled && settings.TradeArmKey == "Off" &&
                settings.TradeBarCollapsed && key.Enabled && show.Checked &&
                !hint.Text.Contains("Chat Seller") && panel.Controls.Find("TradeStatus", true)[0].Text == "Connected",
                "Turning off the key should preserve panel controls and status.");
            canSave = false;
            key.SelectedItem = "Ctrl+Shift+F7";
            show.Checked = false;
            link.Checked = false;
            reset.PerformClick();
            Check(changes == 2 && settings.TradeLinkEnabled && link.Checked && settings.TradeArmKey == "Off" &&
                settings.TradeBarCollapsed && show.Checked && settings.TradePanelActive &&
                (string)key.SelectedItem == "Off", "Trade settings must roll back failed saves.");
            canSave = true;
            key.SelectedItem = "Ctrl+Shift+F7";
            Check(settings.TradeBarCollapsed, "Changing a shortcut must preserve a collapsed bar.");
            show.Checked = false;
            Check(changes == 4 && !settings.ShowTradePanel && settings.TradeLinkEnabled && link.Checked &&
                !settings.TradePanelActive && !settings.TradeBarCollapsed && !key.Enabled && settings.TradeArmKey == "Ctrl+Shift+F7",
                "Hiding the panel must pause the link and preserve the selected shortcut.");
            link.Checked = false;
            Check(changes == 5 && !show.Enabled && !show.Checked && !settings.ShowTradePanel && !settings.TradePanelActive,
                "Disabling the link lost the saved visibility preference.");
            link.Checked = true;
            Check(changes == 6 && show.Enabled && !show.Checked && !settings.TradePanelActive &&
                !key.Enabled && settings.TradeArmKey == "Ctrl+Shift+F7",
                "Re-enabling the link must remember a hidden panel.");
            canSave = false;
            show.Checked = true;
            Check(changes == 6 && !settings.ShowTradePanel && !show.Checked && !key.Enabled && settings.TradeLinkEnabled &&
                settings.TradeArmKey == "Ctrl+Shift+F7", "Failed panel save must roll back without notifying listeners.");
            canSave = true;
            show.Checked = true;
            Check(changes == 7 && settings.ShowTradePanel && settings.TradePanelActive && key.Enabled &&
                !settings.TradeBarCollapsed && (string)key.SelectedItem == "Ctrl+Shift+F7",
                "Showing the panel must expand the bar and restore its previous shortcut.");
            settings.TradeBarCollapsed = true;
            link.Checked = false;
            Check(!settings.TradeBarCollapsed, "Disabling the browser link must clear the collapsed state.");
            link.Checked = true;
            Check(changes == 9 && settings.TradePanelActive && !settings.TradeBarCollapsed,
                "Re-enabling the browser link must show the bar.");
            show.Checked = false;
            reset.PerformClick();
            Check(changes == 11 && !settings.TradeLinkEnabled && !link.Checked && !key.Enabled && settings.ShowTradePanel &&
                show.Checked && !show.Enabled && settings.TradeArmKey == "Ctrl+Space",
                "Restore defaults must turn off the link and reset panel visibility.");
            settings.TradeBarCollapsed = true;
            reset.PerformClick();
            Check(changes == 12 && !settings.TradeBarCollapsed,
                "Restore defaults must expand the bar even when all shortcuts are already at their defaults.");
        }
    }
}
