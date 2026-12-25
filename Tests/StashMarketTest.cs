using System;
using System.Collections.Specialized;
using System.Drawing;

// Exact names and synthetic quotes only. No live feeds or stored prices.
internal static class StashMarketTest
{
    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException("Stash prices. " + message);
    }

    private static ExpeditionRow Stack(string name, int count, string exchange)
    {
        var row = GroundLoot.Parse(name, Rectangle.Empty, 1);
        Check(row != null && row.Ritual.Name == name, "Missing exact commodity " + name);
        Check(row.Ritual.Fallback() == exchange && new RitualItem { Name = name }.Fallback() == exchange,
            "Incorrect exchange for a recognized or copied " + name);
        row.Ritual.Quantity = count;
        return row;
    }

    internal static void Run()
    {
        Augments();
        Stack("Breachstone", 1, "Breach");
        Stack("Breach Splinter", 1, "Breach");
        Stack("Breachlord Sac", 1, "Fragments");
        Stack("An Audience with the King", 1, "Fragments");
        Stack("Head of the King", 1, "Fragments");
        Stack("Call of the Shadows", 1, "Fragments");
        Stack("Simulacrum Splinter", 1, "Fragments");
        Stack("Raven-Touched Shard", 1, "SoulCores");
        Stack("Idol of Oak", 1, "Idols");

        var rows = new[] {
            Stack("Diluted Liquid Ire", 10, "Delirium"),
            Stack("Neural Catalyst", 4, "Breach"),
            Stack("Gnawed Rib", 1, "Abyss"),
            Stack("Preserved Rib", 3, "Abyss"),
            Stack("Omen of Greater Exaltation", 4, "Ritual"),
            Stack("Verisium", 13, "Verisium"),
            Stack("Raven's Reflection", 1, "Fragments"),
            Stack("Ancient Diluted Liquid Ire", 1, "Delirium"),
            Stack("Refined Neural Catalyst", 1, "Breach"),
            Stack("Ancient Rib", 1, "Abyss")
        };
        rows[9].Ritual.Verify = true;
        var market = new ExpeditionPricing("Test", rows);
        var stamp = MarketStamp.Read(new NameValueCollection { { "Age", "0" } }, DateTime.UtcNow);
        market.AddScout(new[] {
            new MarketItem { Text = "Exalted Orb", CurrentPrice = 2 },
            new MarketItem { Text = "Divine Orb", CurrentPrice = 400 },
            new MarketItem { Text = "Diluted Liquid Ire", CurrentPrice = 1 },
            new MarketItem { Text = "Distilled Ire", CurrentPrice = 900 },
            new MarketItem { Text = "Neural Catalyst", CurrentPrice = 3 },
            new MarketItem { Text = "Gnawed Rib", CurrentPrice = 6 },
            new MarketItem { Text = "Preserved Rib", CurrentPrice = 10 },
            new MarketItem { Text = "Omen of Greater Exaltation", CurrentPrice = 8 },
            new MarketItem { Text = "Verisium", CurrentPrice = .5 },
            new MarketItem { Text = "Raven's Reflection", CurrentPrice = 0 },
            new MarketItem { Text = "Ancient Rib", CurrentPrice = 2000 }
        }, stamp);
        market.Add("Raven’s Reflection", 2m, "poe.ninja", stamp, 200m);
        market.Add("Ancient Diluted Liquid Ire", 999m, "poe.ninja", stamp.FailedRefresh(), 200m);
        var results = market.Evaluate();
        var expected = new[] { 5m, 6m, 3m, 15m, 16m, 3.25m, 2m };
        for (int i = 0; i < expected.Length; i++)
            Check(results[i].Total == expected[i], "Wrong stack total for " + rows[i].Ritual.Name);
        Check(results[7].Stale && !results[8].Total.HasValue && !results[9].Total.HasValue,
            "Expired, similar tier or unverified stack entered the current prices.");
        var subtotal = new StashValue(results);
        Check(subtotal.Priced.Length == 7 && subtotal.Total == 50.25m && subtotal.Quantity == 36 &&
            subtotal.Stale == 1 && subtotal.Missing == 1 && subtotal.Verify == 1,
            "Fresh subtotal, quantities or missing stack counts.");
    }

    private static void Augments()
    {
        // Page names and Scout categories do not necessarily match the
        // exchange feed. Check both recognized and clipboard-only names.
        foreach (string kind in new[] { "Idols", "Soul Cores", "Kalguuran Runes" })
        {
            int count = SpecialStashCatalog.Count(kind);
            Check(count > 0, "Empty catalogue for " + kind);
            string feed = kind == "Idols" ? "Idols" : kind == "Soul Cores" ? "SoulCores" : "Runes";
            for (int i = 0; i < count; i++)
                Stack(SpecialStashCatalog.NameAt(i, kind), 1, feed);
        }
        Stack("Carved Majesty", 1, "Idols");
        Stack("Jiquani's Thesis", 1, "SoulCores");
        Stack("Vaal Arcanist's Infuser", 1, "Currency");
        Stack("Core Destabiliser", 1, "Currency");

        var rows = new[] {
            Stack("Bear Idol", 7, "Idols"),
            Stack("Soul Core of Vizoma", 2, "SoulCores"),
            Stack("Rune of Liberation", 1, "Runes")
        };
        var stamp = MarketStamp.Read(new NameValueCollection { { "Age", "0" } }, DateTime.UtcNow);
        var unit = new MarketItem { Text = "Exalted Orb", CurrentPrice = 2 };
        var legacy = new MarketItem { Text = "Rune of Acrobatics", CurrentPrice = 6 };
        var market = new ExpeditionPricing("Test", rows);
        market.AddScout(new[] { unit, legacy, new MarketItem { Text = "Bear Idol", CurrentPrice = 4 } }, stamp);
        market.Add("Soul Core of Vizoma", 1.5m, "poe.ninja", stamp);
        var results = market.Evaluate();
        var subtotal = new StashValue(results);
        Check(results[0].Total == 14m && results[1].Total == 3m && results[2].Total == 3m &&
            results[2].Name == "Rune of Liberation" && subtotal.Quantity == 10 && subtotal.Total == 20m,
            "Augment stack values or renamed rune");
        market = new ExpeditionPricing("Test", rows);
        market.AddScout(new[] { unit, legacy, new MarketItem { Text = "Rune of Liberation", CurrentPrice = 8 } }, stamp);
        Check(market.Evaluate()[2].Total == 4m, "Legacy Scout name displaced the current rune quote");
    }
}
