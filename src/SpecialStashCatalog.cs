using System;
using System.Drawing;

// Storage by row, left to right, in the same order as SpecialStashGrid.
// The page fixes the tier and market name, but a stack must also match its
// artwork. In particular the legacy Distilled items share some Liquid icons.
internal static class SpecialStashCatalog
{
    private static readonly string[] Delirium = {
        "Simulacrum Splinter", "Simulacrum", "Raven's Reflection",
        "Diluted Liquid Ire", "Diluted Liquid Guilt", "Diluted Liquid Greed",
        "Liquid Disgust", "Liquid Despair", "Concentrated Liquid Fear",
        "Liquid Paranoia", "Liquid Envy", "Concentrated Liquid Suffering", "Concentrated Liquid Isolation",
        "Ancient Diluted Liquid Ire", "Ancient Diluted Liquid Guilt", "Ancient Diluted Liquid Greed",
        "Ancient Liquid Disgust", "Ancient Liquid Despair", "Ancient Concentrated Liquid Fear",
        "Ancient Liquid Paranoia", "Ancient Liquid Envy", "Ancient Concentrated Liquid Suffering",
        "Ancient Concentrated Liquid Isolation",
        "Potent Liquid Melancholy", "Potent Liquid Ferocity", "Potent Liquid Contempt",
        "Ancient Potent Liquid Melancholy", "Ancient Potent Liquid Ferocity", "Ancient Potent Liquid Contempt"
    };

    private static readonly string[] Catalysts = {
        "Breach Splinter", "Breachstone", "Breachlord Sac",
        "Flesh Catalyst", "Neural Catalyst", "Adaptive Catalyst", "Uul-Netol's Catalyst", "Xoph's Catalyst", "Tul's Catalyst",
        "Esh's Catalyst", "Chayula's Catalyst", "Carapace Catalyst", "Reaver Catalyst",
        "Sibilant Catalyst", "Skittering Catalyst", "Necrotic Catalyst",
        "Refined Flesh Catalyst", "Refined Neural Catalyst", "Refined Adaptive Catalyst",
        "Refined Uul-Netol's Catalyst", "Refined Xoph's Catalyst", "Refined Tul's Catalyst",
        "Refined Esh's Catalyst", "Refined Chayula's Catalyst", "Refined Carapace Catalyst",
        "Refined Reaver Catalyst", "Refined Sibilant Catalyst", "Refined Skittering Catalyst", "Refined Necrotic Catalyst"
    };

    private static readonly string[] Abyss = {
        "Kulemak's Invitation", "Preserved Cranium",
        "Gnawed Jawbone", "Preserved Jawbone", "Ancient Jawbone",
        "Gnawed Collarbone", "Preserved Collarbone", "Ancient Collarbone", "Altered Collarbone",
        "Gnawed Rib", "Preserved Rib", "Ancient Rib", "Preserved Vertebrae",
        "Omen of Abyssal Echoes", "Omen of the Sovereign", "Omen of the Liege", "Omen of the Blackblooded",
        "Omen of Putrefaction", "Omen of Light", "Omen of Sinistral Necromancy", "Omen of Dextral Necromancy"
    };

    private static readonly string[] Omens = {
        "An Audience with the King", "Head of the King", "Call of the Shadows",
        "Omen of Homogenising Coronation", "Omen of Gambling", "Omen of Bartering",
        "Omen of Sinistral Exaltation", "Omen of Dextral Exaltation", "Omen of Greater Exaltation",
        "Omen of Sinistral Erasure", "Omen of Dextral Erasure", "Omen of Whittling",
        "Omen of Homogenising Exaltation", "Omen of Catalysing Exaltation", "Omen of Chaotic Rarity",
        "Omen of Chaotic Quantity", "Omen of Chaotic Monsters", "Omen of Chaotic Effectiveness",
        "Omen of Sinistral Annulment", "Omen of Dextral Annulment", "Omen of Chance", "Omen of the Ancients",
        "Omen of the Blessed", "Omen of Sanctification",
        "Omen of Dextral Crystallisation", "Omen of Sinistral Crystallisation",
        "Omen of Resurgence", "Omen of Amelioration", "Omen of Refreshment",
        "Omen of the Hunt", "Omen of Answered Prayers", "Omen of Secret Compartments", "Omen of Reinforcements"
    };

    private static string[] Slots(string kind)
    {
        switch (kind)
        {
            case "Delirium": return Delirium;
            case "Catalysts": return Catalysts;
            case "Abyss": return Abyss;
            case "Omens": return Omens;
            default: return AugmentStashCatalog.Slots(kind);
        }
    }

    internal static bool Supports(string kind) { return Slots(kind) != null; }

    internal static int Count(string kind)
    {
        string[] slots = Slots(kind);
        return slots == null ? 0 : slots.Length;
    }

    internal static string NameAt(int index, string kind)
    {
        string[] slots = Slots(kind);
        return slots != null && index >= 0 && index < slots.Length ? slots[index] : null;
    }

    internal static string CategoryAt(int index, string kind)
    {
        if (index < 0 || index >= Count(kind)) return null;
        switch (kind)
        {
            case "Delirium": return index < 3 ? "fragments" : "delirium";
            case "Catalysts": return index < 3 ? "fragments" : "breach";
            case "Abyss": return index == 0 ? "fragments" : index < 13 ? "abyss" : "ritual";
            case "Omens": return index == 0 ? "fragments" : "ritual";
            default: return AugmentStashCatalog.CategoryAt(index, kind);
        }
    }

    // Some empty placeholders have enough contrast to match their own
    // fingerprint. Check the centre away from counts and corner badges.
    private static bool HasArtwork(Bitmap frame, Rectangle area)
    {
        int bright = 0;
        for (int y = 4; y <= 16; y++)
        for (int x = 4; x <= 16; x++)
        {
            Color color = frame.GetPixel(area.Left + x * area.Width / 20, area.Top + y * area.Height / 20);
            if (Math.Max(color.R, Math.Max(color.G, color.B)) > 85 && ++bright >= 2) return true;
        }
        return false;
    }

    internal static string Recognize(Bitmap frame, Rectangle cell, int index, string kind, out string category)
    {
        category = CategoryAt(index, kind);
        string name = NameAt(index, kind);
        if (name == null || frame == null || cell.Width < 24 || cell.Height < 24 ||
            !new Rectangle(Point.Empty, frame.Size).Contains(cell)) return null;

        // The frame is one bevel wide even on the large fragment slots.
        bool sac = name == "Breachlord Sac", head = name == "Head of the King";
        int inset = (int)Math.Round(cell.Height * 5.0 / (sac ? 144 : 76));
        Rectangle area = Rectangle.Inflate(cell, -inset, -inset);
        if (!HasArtwork(frame, area)) return null;
        if (head)
        {
            // Its 3x2 inventory thumbnail is centred in a wide 2x1 stash slot.
            int width = Math.Min(area.Width, area.Height * 3 / 2);
            area.X += (area.Width - width) / 2;
            area.Width = width;
        }
        if (head || sac)
        {
            // On small interfaces rounding the centre can cost a pixel.
            for (int radius = 0; radius <= 1; radius++)
            for (int y = -radius; y <= radius; y++)
            for (int x = -radius; x <= radius; x++)
            {
                if (Math.Max(Math.Abs(x), Math.Abs(y)) != radius) continue;
                Rectangle shifted = area;
                shifted.Offset(x, y);
                var icon = RitualIcons.Identify(frame, shifted, head ? 3 : 2, 2);
                if (icon != null) return icon.Name == name && icon.Category == category ? name : null;
            }
            return null;
        }
        return RitualIcons.MatchesSpecialSlot(frame, area, name, category) ? name : null;
    }
}
