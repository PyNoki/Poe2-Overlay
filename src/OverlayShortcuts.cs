using System;
using System.Collections.ObjectModel;
using System.Windows.Forms;

internal static class OverlayShortcuts
{
    internal const string DefaultScan = "F6";
    internal const string DefaultVerify = "Ctrl+C";

    // F5 belongs to vendor filters. Only these keys can come from a saved profile.
    internal static readonly ReadOnlyCollection<Keys> FunctionKeys = Array.AsReadOnly(new[]
    {
        Keys.F1, Keys.F2, Keys.F3, Keys.F4, Keys.F6, Keys.F7, Keys.F8, Keys.F9, Keys.F10, Keys.F11
    });

    internal static Keys FunctionKey(string name)
    {
        if (String.IsNullOrWhiteSpace(name)) return Keys.None;
        name = name.Trim();
        foreach (Keys key in FunctionKeys)
            if (String.Equals(key.ToString(), name, StringComparison.OrdinalIgnoreCase))
                return key;
        return Keys.None;
    }

    internal static void Normalize(ShopSettings settings)
    {
        Keys scan = FunctionKey(settings.ScanKey);
        Keys verify = FunctionKey(settings.VerifyKey);
        settings.ScanKey = scan == Keys.None ? DefaultScan : scan.ToString();
        settings.VerifyKey = verify == Keys.None || verify.ToString() == settings.ScanKey
            ? DefaultVerify : verify.ToString();
    }

    internal static string ScanLabel(ShopSettings settings)
    {
        return (settings.ExpeditionF6 ? settings.ScanKey + " or " : "") + "Ctrl+Alt+" + settings.ScanKey;
    }
}
