using System;
using System.Collections.Generic;

internal sealed class FilterOptions
{
    public bool Enabled = true, Notify = true;
    public decimal HideBelow = 0m, Highlight = 5m;
    public string Source = "";
    public string Currency = "ex";
    public Dictionary<string,string> Rules = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
}

internal sealed class FilterSource
{
    public string Id = "", Name = "", Path = "";
    public override string ToString() { return Name; }
}

internal sealed class FilterEntry
{
    public string Key = "", Name = "", Category = "", Status = "";
    public decimal? Price = null;
    public string Conditions = "";
    public bool Stackable = false, Gear = false;
    internal LootVariant Variant = LootVariant.Unknown;
    internal const string UniquePrefix = "Unique:";
    internal bool UniqueOnly { get { return Key.StartsWith(UniquePrefix, StringComparison.OrdinalIgnoreCase); } }
    internal string BaseName { get { return UniqueOnly ? Key.Substring(UniquePrefix.Length) : Name; } }
    internal string UniqueKey { get { return UniquePrefix + BaseName; } }
    internal bool SupportsUnique { get { return Gear || Category == "Tablets"; } }
    internal string[] UniqueTitles;
    internal FilterEntry Regular { get; private set; }

    // Project a checked catalog entry without putting a second copy of the same
    // base into the scanner's catalog. Unique rules have style controls only.
    internal FilterEntry UniqueVersion()
    {
        if (!SupportsUnique || !Conditions.EndsWith("\nRarity <= Rare", StringComparison.Ordinal))
            throw new InvalidOperationException("Only catalog gear and tablets can have a separate unique rule.");
        return new FilterEntry {
            Key = UniqueKey, Name = "Unique " + Name, Category = "Uniques", Regular = this,
            Conditions = Conditions.Replace("Rarity <= Rare", "Rarity Unique")
        };
    }

    internal string DropName
    {
        get { return Variant == LootVariant.Superior || Variant == LootVariant.Exceptional ? Variant + " " + Name : Name; }
    }
    internal FilterEntry WithVariant(LootVariant variant)
    {
        var copy = (FilterEntry)MemberwiseClone();
        copy.Variant = variant;
        return copy;
    }
    public override string ToString() { return Name; }
}
