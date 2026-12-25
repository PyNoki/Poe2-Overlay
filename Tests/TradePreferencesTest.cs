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
        Check(!settings.TradeLinkEnabled && settings.TradeArmKey == "Ctrl+Space", "Trade link must be opt-in.");
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "<ShopSettings><SellerPauseKey>F8</SellerPauseKey></ShopSettings>");
            settings = ShopSettings.Load(path);
            Check(!settings.TradeLinkEnabled && settings.TradeArmKey == "Ctrl+Space" && settings.SellerPauseKey == "F8",
                "Migration must preserve Chat Seller without enabling the link.");
            settings.TradeLinkEnabled = true;
            settings.TradeArmKey = " ctrl+shift+f11 ";
            settings.Save(path);
            var saved = ShopSettings.Load(path);
            Check(saved.TradeLinkEnabled && saved.TradeArmKey == "Ctrl+Shift+F11" && saved.SellerPauseKey == "F8",
                "Trade link setting or shortcut failed to round trip.");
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
            var key = (ComboBox)panel.Controls.Find("TradeArmKey", true)[0];
            var hint = panel.Controls.Find("TradeHint", true)[0];
            var reset = (Button)panel.Controls.Find("RestoreDefaults", true)[0];
            Check(!link.Checked && !key.Enabled && (string)key.SelectedItem == "Ctrl+Space" &&
                key.DropDownStyle == ComboBoxStyle.DropDownList && key.Items.Count == 14 &&
                key.Items.Contains("Off") && key.Items.Contains("Ctrl+Shift+Space"), "Trade shortcut defaults.");
            foreach (Keys function in OverlayShortcuts.FunctionKeys)
                Check(key.Items.Contains("Ctrl+Shift+" + function), "Missing trade shortcut for " + function);
            link.Checked = true;
            Check(changes == 1 && settings.TradeLinkEnabled && key.Enabled && hint.Text.Contains("Chat Seller") &&
                settings.SellerPauseKey == "Ctrl+Space", "Show priority without changing Chat Seller.");
            panel.SetTradeStatus("Connected");
            key.SelectedItem = "Off";
            Check(changes == 2 && settings.TradeLinkEnabled && settings.TradeArmKey == "Off" &&
                !hint.Text.Contains("Chat Seller") && panel.Controls.Find("TradeStatus", true)[0].Text == "Connected",
                "Turning off the key should preserve panel controls and status.");
            canSave = false;
            key.SelectedItem = "Ctrl+Shift+F7";
            link.Checked = false;
            reset.PerformClick();
            Check(changes == 2 && settings.TradeLinkEnabled && link.Checked && settings.TradeArmKey == "Off" &&
                (string)key.SelectedItem == "Off", "Trade settings must roll back failed saves.");
            canSave = true;
            reset.PerformClick();
            Check(changes == 3 && !settings.TradeLinkEnabled && !link.Checked && !key.Enabled &&
                settings.TradeArmKey == "Ctrl+Space", "Restore defaults must also turn off the trade link.");
        }
    }
}
