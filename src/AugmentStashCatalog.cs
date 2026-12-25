// Fixed Augment storage positions, in the row order used by SpecialStashGrid.
internal static class AugmentStashCatalog
{
    private static readonly string[] Idols = {
        "Snake Idol", "Primate Idol", "Owl Idol", "Cat Idol", "Wolf Idol", "Boar Idol", "Bear Idol", "Ox Idol",
        "Stag Idol", "Rabbit Idol", "Fox Idol", "Panther Idol", "Stoat Idol", "Hawk Idol", "Bat Idol",
        "Idol of Sirrius", "Idol of Thruldana", "Idol of Grold", "Idol of Eeshta", "Idol of Egrin",
        "Idol of Maxarius", "Idol of Ralakesh",
        "Idol of Greust", "Idol of Yeena", "Idol of Eramir", "Idol of Oak", "Idol of Alira",
        "Idol of Kraityn", "Idol of Silk",
        "Idol of the Sycophant", "Idol of the Martyr", "Idol of the Pharisee"
    };

    private static readonly string[] SoulCores = {
        "Soul Core of Topotante", "Soul Core of Tacati", "Soul Core of Opiloti", "Soul Core of Jiquani",
        "Soul Core of Zalatl", "Soul Core of Citaqualotl", "Soul Core of Puhuarte", "Soul Core of Tzamoto",
        "Soul Core of Xopec", "Soul Core of Quipolatl", "Soul Core of Ticaba", "Soul Core of Atmohua",
        "Soul Core of Cholotl", "Soul Core of Zantipi", "Soul Core of Azcapa", "Soul Core of Vizoma",
        "Atmohua's Soul Core of Retreat", "Hayoxi's Soul Core of Heatproofing", "Zalatl's Soul Core of Insulation",
        "Topotante's Soul Core of Dampening", "Cholotl's Soul Core of War", "Quipolatl's Soul Core of Flow",
        "Tzamoto's Soul Core of Ferocity", "Uromoti's Soul Core of Attenuation",
        "Opiloti's Soul Core of Assault", "Guatelitzi's Soul Core of Endurance", "Xopec's Soul Core of Power",
        "Estazunti's Soul Core of Convalescence", "Tacati's Soul Core of Affliction", "Xipocado's Soul Core of Dominion",
        "Citaqualotl's Soul Core of Foulness",
        "Jiquani's Soul Core of Automation", "Jiquani's Soul Core of Malediction", "Jiquani's Soul Core of Targeting",
        "Jiquani's Soul Core of Rallying", "Jiquani's Soul Core of Radiance", "Jiquani's Soul Core of Severing",
        "Jiquani's Soul Core of Rippling",
        "Jiquani's Soul Core of Quaking", "Jiquani's Soul Core of Munitions", "Jiquani's Soul Core of Snares",
        "Jiquani's Soul Core of Abundance", "Jiquani's Soul Core of Squalls", "Jiquani's Soul Core of Thundering",
        "Atziri's Soul Core of Devotion", "Atziri's Soul Core of Vitality", "Atziri's Soul Core of Alacrity",
        "Atziri's Soul Core of Inoculation"
    };

    private static readonly string[] KalguuranRunes = {
        "Warding Rune of Reinforcement", "Warding Rune of Protection", "Warding Rune of Disintegration",
        "Warding Rune of Symbiosis", "Warding Rune of Stability", "Warding Rune of Glancing",
        "Warding Rune of Armature", "Warding Rune of Obsession", "Warding Rune of Equinox",
        "Warding Rune of Desperation", "Warding Rune of Courage", "Warding Rune of Nourishment",
        "Warding Rune of Heart", "Warding Rune of Annihilation", "Warding Rune of Salvaging",
        "Warding Rune of Bodyguards", "Warding Rune of Hollowing",
        // The Ancient block follows RuneOfTheAncients 1-13, then 27-29.
        // The last three reuse the same artwork as the first three.
        "Ancient Rune of Splinters", "Ancient Rune of Dueling", "Ancient Rune of the Titan",
        "Ancient Rune of Shattering", "Ancient Rune of Prowess", "Ancient Rune of Control",
        "Ancient Rune of Discovery", "Ancient Rune of Decay", "Ancient Rune of Witchcraft",
        "Ancient Rune of the Horde", "Ancient Rune of Animosity", "Ancient Rune of Detonation",
        "Ancient Rune of Retaliation", "Ancient Rune of Extraction", "Ancient Rune of Blades",
        "Ancient Rune of Mechanism",
        "Rune of Vitality", "Rune of the Hunt", "Rune of Liberation", "Rune of Culmination", "Rune of Renown",
        "Rune of Accumulation", "Rune of Foundations", "Rune of the Prism", "Rune of the Blossom",
        "Rune of Consistency", "Rune of Reach", "Rune of Vital Flame", "Rune of Confrontation",
        "Passion of Aldur", "Breath of Aldur", "Ire of Aldur", "Betrayal of Aldur",
        "Serle's Triumph", "Cadigan's Epiphany", "Astrid's Creativity",
        "Uhtred's Sidereus", "Kolr's Hunt", "Vorana's Carnage", "Thrud's Might", "Medved's Tending",
        "Katla's Gloom", "Masterwork Rune", "Aldur's Legacy"
    };

    internal static string[] Slots(string kind)
    {
        switch (kind)
        {
            case "Idols": return Idols;
            case "Soul Cores": return SoulCores;
            case "Kalguuran Runes": return KalguuranRunes;
            default: return null;
        }
    }

    internal static string CategoryAt(int index, string kind)
    {
        var slots = Slots(kind);
        if (slots == null || index < 0 || index >= slots.Length) return null;
        // Categories follow the icon index. Scout splits each of these
        // pages across more than one encounter group.
        if (kind == "Idols")
            return (index >= 1 && index <= 10) || (index >= 15 && index <= 21) ? "idol" : "ritual";
        if (kind == "Soul Cores")
            return index == 15 || index >= 31 ? "vaal" : "ultimatum";
        return "runes";
    }
}
