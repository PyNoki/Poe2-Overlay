using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;

internal static class CraftMarketCases
{
    private static void Check(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException("Craft market: " + detail);
    }

    private static MarketItem Item(string name, double price)
    {
        return new MarketItem { Text = name, CurrentPrice = price };
    }

    private static void CheckQuotes()
    {
        var now = DateTime.UtcNow;
        var stamp = MarketStamp.Read(new NameValueCollection { { "Age", "60" } }, now);
        var old = MarketStamp.Read(new NameValueCollection { { "Age", "900" } }, now);
        var market = new CraftMarket("League A");
        var ex = Item("Exalted Orb", 0.5);
        var div = Item("Divine Orb", 125);
        market.AddScout(new[] { div }, stamp);
        market.AddScout(new[] { div, ex, ex }, stamp);
        Check(market.Price("Divine Orb") == null && market.Price("exalted orb") == 1m, "missing or ambiguous unit");
        market.AddScout(new[] { ex, div, Item("Perfect Essence of Battle", 1.25),
            Item("Sanguine Iron", 150), Item("Omen of Dextral Exaltation", 2.5),
            Item("Chaos Orb", 7), Item("chaos orb", 8), Item("Regal Orb", 0),
            Item("Infinite", Double.PositiveInfinity), Item("NaN", Double.NaN),
            new MarketItem { Text = "Sword", Name = "Unique", Type = "Sword", CurrentPrice = 123 }
        }, stamp);
        Check(market.Price("DIVINE ORB") == 250m && market.Price("Sanguine Iron") == 300m &&
            market.Price("Perfect Essence of Battle") == 2.5m && market.Price("Essence of Battle") == null &&
            market.Price("Omen of Dextral Exaltation") == 5m, "wrong name or reference unit");
        foreach (string absent in new[] { "Sword", "Chaos Orb", "Regal Orb", "Infinite", "NaN", "unknown" })
            Check(!market.Quotes.ContainsKey(absent), "priced ambiguous or invalid " + absent);
        var quote = market.Quotes["Divine Orb"];
        Check(quote.Source == "POE2 Scout" && quote.SnapshotUtc == stamp.SnapshotUtc &&
            quote.FreshUntilUtc == stamp.FreshUntilUtc && quote.Fresh, "lost quote provenance");
        market.Add("Exalted Orb", 2m, "other", stamp);
        market.Add("Divine Orb", 3m, "other", old);
        Check(market.Price("Exalted Orb") == 1m && market.Price("Divine Orb") == 250m, "overwrote unit or fresh price");
        market.Add("Regal Orb", 3m, "old", old);
        market.Add("Chaos Orb", 8m, "failed", stamp.FailedRefresh());
        Check(market.Price("Regal Orb") == null && market.Price("Chaos Orb") == null &&
            !market.Quotes["Regal Orb"].Fresh, "expired or failed quotes treated as fresh");
        market.Add("Regal Orb", 1.2m, "poe.ninja", stamp);
        Check(market.Price("Regal Orb") == 1.2m && new CraftMarket("League B").Price("Regal Orb") == null,
            "stale price retained or leaked across leagues");
    }

    private static void CheckBands()
    {
        var now = new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
        var bands = new Dictionary<string, object> {
            { "<75", new { latestDay = "2026-12-22", priceFrom = "2026-12-21", medianEx = 1, priceListings = 400 } },
            { "80", new { latestDay = "2026-12-23", priceFrom = "2026-12-23", medianEx = 2, priceListings = 4, listings = 400 } },
            { "81", new { latestDay = "2026-12-19", priceFrom = "2026-12-18", medianEx = 3, priceListings = 50 } },
            { "82", new { latestDay = "2026-12-23", priceFrom = "2026-10-23", medianEx = 4, priceListings = 50 } },
            { "83+", new { latestDay = "2026-12-23", priceFrom = "2026-12-21", medianEx = 55.2m, priceListings = 5 } }
        };
        var duplicate = new { nameEn = "Duplicate", baseKind = "normal", bands };
        var snapshot = new { league = "League A", asOfDay = "2026-12-23", windowDays = 14, items = new[] {
            new { nameEn = "Greatsword", baseKind = "normal", bands },
            new { nameEn = "Greatsword", baseKind = "exceptional", bands }, duplicate, duplicate
        }};
        var serializer = new JavaScriptSerializer();
        string html = "<script>self.__next_f.push(" +
            serializer.Serialize(new object[] { 1, "a:" + serializer.Serialize(snapshot) }) + ")</script>";
        var bases = BasePriceMarket.ReadCraftBases(html, "League A", now);
        Check(bases.Count == 1 && bases["Greatsword"].Count == 2, "invalid or ambiguous base quotes");
        var high = bases["Greatsword"]["83+"];
        Check(high.Exalted == 55.2m && high.Day == "2026-12-23" && high.From == "2026-12-21" && high.Listings == 5,
            "lost level band, price or sample");
        Check(BasePriceMarket.ReadCraftBases(html, "League B", now).Count == 0 &&
            BasePriceMarket.ReadCraftBases(html, "League A", now.AddDays(3)).Count == 0, "league mismatch or stale table");
    }

    internal static void Run()
    {
        CheckQuotes();
        CheckBands();
        var leagues = new[] {
            new MarketLeague { Value = "Standard" }, new MarketLeague { Value = "Old season" },
            new MarketLeague { Value = "HC Current", IsCurrent = true },
            new MarketLeague { Value = "Current", IsCurrent = true }
        };
        Check(CraftMarket.TradeLeague(leagues, "") == "Current" &&
            CraftMarket.TradeLeague(leagues, "standard") == "Standard" &&
            CraftMarket.TradeLeague(leagues, "HC Current") == "HC Current", "incorrect league");
        foreach (string retired in new[] { "Old season", "Missing" })
        {
            try { CraftMarket.TradeLeague(leagues, retired); Check(false, "inactive league"); }
            catch (IOException) { }
        }
        try
        {
            CraftMarket.LoadAsync("", null, null, new CancellationToken(true)).GetAwaiter().GetResult();
            Check(false, "ignored cancellation");
        }
        catch (OperationCanceledException) { }
    }
}
