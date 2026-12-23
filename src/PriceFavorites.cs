using System;
using System.Collections.Generic;
using System.ComponentModel;

public enum PriceFavoriteKind
{
    BaseItem,
    Currency
}

public sealed class PriceFavorite
{
    public string Name { get; set; }
    public PriceFavoriteKind Kind { get; set; }
    public string TradeId { get; set; }

    [DefaultValue("Normal")]
    public string Rarity { get; set; }

    public PriceFavorite()
    {
        Rarity = "Normal";
    }

    internal bool SameIdentity(PriceFavorite other)
    {
        return other != null && Kind == other.Kind &&
            String.Equals((Name ?? "").Trim(), (other.Name ?? "").Trim(), StringComparison.OrdinalIgnoreCase) &&
            (Kind == PriceFavoriteKind.Currency || String.Equals(Rarity, other.Rarity, StringComparison.OrdinalIgnoreCase));
    }

    public override string ToString()
    {
        return Kind == PriceFavoriteKind.BaseItem && !String.IsNullOrWhiteSpace(Rarity)
            ? Name + " (" + Rarity + ")"
            : Name;
    }

    internal static IEnumerable<PriceFavorite> StarterItems()
    {
        return new[]
        {
            new PriceFavorite { Name = "Irradiated Tablet" },
            new PriceFavorite { Name = "Ritual Tablet" },
            new PriceFavorite { Name = "Breach Tablet" },
            new PriceFavorite { Name = "Heavy Belt" },
        };
    }
}
