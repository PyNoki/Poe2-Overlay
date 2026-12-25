using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Forms;

internal static class OverlayShortcuts
{
    internal const string DefaultScan = "F6";
    internal const string DefaultVerify = "Ctrl+C";
    internal const string DefaultVendor = "F5";
    internal const string DefaultSeller = "Space";
    internal const string DefaultSellerPause = "Ctrl+Space";
    internal const string DefaultTradeKey = "Ctrl+Space";
    internal const string Combo = "Ctrl+Alt+";

    internal static readonly ReadOnlyCollection<Keys> FunctionKeys = Array.AsReadOnly(new[]
    {
        Keys.F1, Keys.F2, Keys.F3, Keys.F4, Keys.F5, Keys.F6, Keys.F7, Keys.F8, Keys.F9, Keys.F10, Keys.F11
    });

    // Keep native advanced item copy and the fixed seller, price and preset commands available.
    internal static readonly ReadOnlyCollection<string> VendorKeys = Array.AsReadOnly(
        FunctionKeys.Select(k => k.ToString()).Concat(FunctionKeys.Select(k => Combo + k))
            .Concat("ABDEFGHILMNOQRSTUWXYZ".Select(letter => Combo + letter)).ToArray());
    internal static readonly ReadOnlyCollection<string> SellerKeys = Array.AsReadOnly(
        new[] { DefaultSeller }.Concat(VendorKeys).ToArray());
    internal static readonly ReadOnlyCollection<string> SellerPauseKeys = Array.AsReadOnly(
        new[] { DefaultSellerPause }.Concat(VendorKeys).ToArray());
    internal static readonly ReadOnlyCollection<string> TradeKeys = Array.AsReadOnly(
        new[] { "Off", DefaultTradeKey, "Ctrl+Shift+Space" }
            .Concat(FunctionKeys.Select(key => "Ctrl+Shift+" + key)).ToArray());

    internal static Keys FunctionKey(string name)
    {
        if (String.IsNullOrWhiteSpace(name)) return Keys.None;
        name = name.Trim();
        foreach (Keys key in FunctionKeys)
            if (String.Equals(key.ToString(), name, StringComparison.OrdinalIgnoreCase))
                return key;
        return Keys.None;
    }

    internal static uint Modifiers(string binding)
    {
        if (binding == DefaultSellerPause) return 2u; // MOD_CONTROL
        return binding != null && binding.StartsWith(Combo, StringComparison.Ordinal) ? 3u : 0u;
    }

    internal static bool Modified(string binding)
    {
        return Modifiers(binding) != 0;
    }

    internal static Keys Key(string binding)
    {
        if (binding == DefaultSeller || binding == DefaultSellerPause) return Keys.Space;
        if (!Modified(binding)) return FunctionKey(binding);
        string name = binding.Substring(Combo.Length);
        if (name.Length == 1)
            return VendorKeys.Contains(binding) ? (Keys)name[0] : Keys.None;
        return FunctionKey(name);
    }

    // A function key can also have a Ctrl+Alt fallback or a temporary verify
    // binding. Give it one owner even while its other combinations are inactive.
    internal static string Conflict(string scan, string verify, string vendor, string seller, string pause = null)
    {
        var keys = new[] { scan, verify, vendor, seller, pause };
        var actions = new[] { "Scan stash and rewards", "Verify slot", "Vendor filters", "Chat Seller", "Pause / resume" };
        for (int i = 0; i < keys.Length; i++)
        {
            Keys key = Key(keys[i]);
            if (key == Keys.None) continue;
            for (int j = 0; j < i; j++)
                if (key == Key(keys[j]) && (key != Keys.Space || Modifiers(keys[i]) == Modifiers(keys[j])))
                    return key + " is already assigned. Choose different keys for " + actions[j] + " and " + actions[i] + ".";
        }
        return null;
    }

    private static string Choice(IEnumerable<string> choices, string saved, string fallback)
    {
        return choices.FirstOrDefault(s => String.Equals(s, (saved ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) ?? fallback;
    }

    internal static string TradeKey(string value)
    {
        return Choice(TradeKeys, value, DefaultTradeKey);
    }

    internal static void Normalize(ShopSettings settings)
    {
        settings.TradeArmKey = TradeKey(settings.TradeArmKey);
        Keys scan = FunctionKey(settings.ScanKey);
        Keys verify = FunctionKey(settings.VerifyKey);
        settings.ScanKey = scan == Keys.None ? DefaultScan : scan.ToString();
        settings.VendorKey = Choice(VendorKeys, settings.VendorKey, DefaultVendor);
        if (Key(settings.VendorKey) == Key(settings.ScanKey))
        {
            if (scan == Keys.F5) settings.ScanKey = DefaultScan;
            else settings.VendorKey = DefaultVendor;
        }
        settings.VerifyKey = verify == Keys.None || verify == Key(settings.ScanKey) || verify == Key(settings.VendorKey)
            ? DefaultVerify : verify.ToString();
        settings.SellerKey = Choice(SellerKeys, settings.SellerKey, DefaultSeller);
        if (Conflict(settings.ScanKey, settings.VerifyKey, settings.VendorKey, settings.SellerKey) != null)
            settings.SellerKey = DefaultSeller;
        settings.SellerPauseKey = Choice(SellerPauseKeys, settings.SellerPauseKey, DefaultSellerPause);
        if (Conflict(settings.ScanKey, settings.VerifyKey, settings.VendorKey, settings.SellerKey, settings.SellerPauseKey) != null)
            settings.SellerPauseKey = DefaultSellerPause;
    }

    internal static string ScanLabel(ShopSettings settings)
    {
        return (settings.ExpeditionF6 ? settings.ScanKey + " or " : "") + Combo + settings.ScanKey;
    }
}
