using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// Only the visual and audio fields can travel between items. A style has no
// item identity, visibility, rarity, tier, level or quantity conditions.
internal class LootStyle
{
    public string TextColor = "#F6F1E4", BorderColor = "#CEAA61", BackgroundColor = "#1F1B28";
    public int FontSize = 38, Sound = 0, Volume = 150;
    public string Beam = "None", Icon = "None", IconColor = "Yellow", CustomSound = "";
    public bool Mute = false;

    internal void CopyTo(LootStyle target, bool effects)
    {
        target.TextColor = TextColor;
        target.BorderColor = BorderColor;
        target.BackgroundColor = BackgroundColor;
        target.FontSize = FontSize;
        if (!effects) return;
        target.Beam = Beam;
        target.Icon = Icon;
        target.IconColor = IconColor;
        target.Sound = Sound;
        target.Volume = Volume;
        target.CustomSound = CustomSound;
        target.Mute = Mute;
    }
}

internal sealed class LootPreset
{
    // Only saved presets get an identity. Palette and currency samples are
    // one-off copies, even when their settings match a saved preset.
    public string Id = "";
    public string Name;
    public bool Effects;
    public LootStyle Style;
    internal const int NameLimit = 32;

    internal static LootPreset Capture(string name, LootStyle source, bool effects)
    {
        var copy = new LootStyle();
        source.CopyTo(copy, effects);
        return new LootPreset { Name = name.Trim(), Effects = effects, Style = copy };
    }

    internal void ApplyTo(LootStyle target)
    {
        Style.CopyTo(target, Effects);
        var rule = target as LootRule;
        if (rule != null) rule.PresetId = Id;
    }

    internal bool Matches(LootStyle item)
    {
        return item.TextColor == Style.TextColor && item.BorderColor == Style.BorderColor &&
            item.BackgroundColor == Style.BackgroundColor && item.FontSize == Style.FontSize &&
            (!Effects || item.Sound == Style.Sound && item.CustomSound == Style.CustomSound &&
                item.Volume == Style.Volume && item.Mute == Style.Mute && item.Beam == Style.Beam &&
                item.Icon == Style.Icon && item.IconColor == Style.IconColor);
    }

    internal static bool ValidName(string name)
    {
        return !String.IsNullOrWhiteSpace(name) && name == name.Trim() && name.Length <= NameLimit &&
            !name.Any(Char.IsControl) && !Reserved.Contains(name);
    }

    internal static void Validate(List<LootPreset> presets)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (presets == null || presets.Any(p => p == null || !ValidName(p.Name) ||
            !names.Add(p.Name) || !LootRules.ValidStyle(p.Style)))
            throw new IOException("Check the saved loot presets and their names.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var preset in presets)
        {
            // Old profiles stored only an independent copy of each style.
            // Never infer links from coincidentally identical colors.
            if (String.IsNullOrEmpty(preset.Id)) preset.Id = Guid.NewGuid().ToString("N");
            Guid id;
            if (!Guid.TryParseExact(preset.Id, "N", out id) || !ids.Add(preset.Id))
                throw new IOException("Check the saved loot preset identifiers.");
        }
    }

    private static LootPreset Label(string name, string text, string border, string fill, int size = 42)
    {
        return new LootPreset { Name = name, Style = new LootStyle {
            TextColor = text, BorderColor = border, BackgroundColor = fill, FontSize = size } };
    }

    // The first row is also available directly in the inspector.
    internal static readonly LootPreset[] Colors = {
        new LootPreset { Name = "Classic", Style = new LootStyle() },
        Label("Gold",     "#FFECAB", "#FFC754", "#492609", 45),
        Label("Frost",    "#BAF7FF", "#69DFEB", "#0E3540"),
        Label("Violet",   "#FAE4FF", "#EE98FB", "#401854"),
        Label("Crimson",  "#FFE3DF", "#FF5964", "#590E21"),
        Label("Ember",    "#FFE0A1", "#FF8037", "#572305"),
        Label("Lime",     "#E2FF88", "#B0F14F", "#263518"),
        Label("Jade",     "#B5FFDA", "#40E7A0", "#07382B"),
        Label("Rose",     "#FFD4EC", "#FF76BA", "#511834"),
        Label("Lilac",    "#E7DBFF", "#AD8AFF", "#30235D"),
        Label("Sapphire", "#D1E2FF", "#699FFF", "#10295E"),
        Label("Silver",   "#F2F5FA", "#A4B4C9", "#282E3B", 38),
        Label("Coral",    "#420C15", "#FF6856", "#FF9F88"),
        Label("Sunrise",  "#3D1D02", "#FFA41A", "#FFE26E"),
        Label("Mint",     "#00342D", "#28C6AB", "#8EFFD9"),
        Label("Glacier",  "#102342", "#5CB5FF", "#ACDEFF"),
        Label("Orchid",   "#390941", "#D258F3", "#F1ABFF"),
        Label("Ivory",    "#352314", "#CDA571", "#FFF1D1", 40),
        Label("Ink",      "#14141C", "#9999AA", "#FFFFFF", 40),
        Label("Midnight", "#B5BACF", "#585E7D", "#101124", 32)
    };

    private static LootPreset Effect(string name, string text, string border, string fill,
        string color, string icon, int alert, int volume)
    {
        var preset = Label(name, text, border, fill, 45);
        preset.Effects = true;
        preset.Style.Beam = preset.Style.IconColor = color;
        preset.Style.Icon = icon;
        preset.Style.Sound = alert;
        preset.Style.Volume = volume;
        return preset;
    }

    internal static readonly LootPreset[] Full = {
        Effect("Jackpot", "#FFEA60", "#FFFF00", "#190C00", "Yellow", "Star", 6, 250),
        Effect("Inferno", "#FFFFFF", "#FFCB85", "#A32107", "Orange", "Triangle", 4, 200),
        Effect("Bloom", "#122519", "#32FF8E", "#9CFFBC", "Green", "Diamond", 2, 150),
        Effect("Aurora", "#01183D", "#43D9FF", "#A1FFFF", "Cyan", "Kite", 3, 150),
        Effect("Nova", "#FFFFFF", "#F4AEFF", "#742DA8", "Purple", "Moon", 9, 180),
        Effect("Prism", "#410027", "#FF53AB", "#FFABE0", "Pink", "Hexagon", 8, 180),
        Effect("Beacon", "#FFFFFF", "#FFFFFF", "#122445", "White", "Circle", 0, 150),
        Capture("Silent", new LootStyle { TextColor = "#B3BCCC", BorderColor = "#555D70",
            BackgroundColor = "#181C26", FontSize = 32, Mute = true }, true)
    };

    private static readonly HashSet<string> Reserved = new HashSet<string>(
        Colors.Concat(Full).Select(p => p.Name).Concat(new[] { "Divine", "Exalted", "Chaos" }),
        StringComparer.OrdinalIgnoreCase);
}
