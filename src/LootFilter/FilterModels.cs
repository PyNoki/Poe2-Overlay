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
