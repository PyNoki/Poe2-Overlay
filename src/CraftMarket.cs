using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

internal sealed class CraftQuote
{
    private readonly MarketStamp stamp;
    public decimal Exalted { get; private set; }
    public string Source { get; private set; }
    public DateTime SnapshotUtc { get; private set; }
    public DateTime FreshUntilUtc { get { return stamp == null ? DateTime.MaxValue : stamp.FreshUntilUtc; } }
    public bool Fresh { get { return stamp == null || stamp.FreshAt(DateTime.UtcNow); } }

    internal CraftQuote(decimal exalted, string source, MarketStamp stamp)
    {
        this.stamp = stamp;
        Exalted = exalted;
        Source = source;
        SnapshotUtc = stamp == null ? DateTime.UtcNow : stamp.SnapshotUtc;
    }
}

// A single league per dashboard. Retain the expiry of every quote so the
// dashboard can stop using automatic costs while it remains open.
internal sealed class CraftMarket
{
    private const string Unit = "Exalted Orb";
    private readonly Dictionary<string, CraftQuote> prices =
        new Dictionary<string, CraftQuote>(StringComparer.OrdinalIgnoreCase);
    internal readonly ReadOnlyDictionary<string, CraftQuote> Quotes;
    internal readonly string League;

    internal CraftMarket(string league)
    {
        League = league;
        prices[Unit] = new CraftQuote(1m, "Exchange unit", null);
        Quotes = new ReadOnlyDictionary<string, CraftQuote>(prices);
    }

    internal decimal? Price(string name)
    {
        CraftQuote quote;
        return name != null && prices.TryGetValue(name.Trim(), out quote) && quote.Fresh
            ? quote.Exalted : (decimal?)null;
    }

    internal static string TradeLeague(MarketLeague[] leagues, string requested)
    {
        // Scout still lists archived challenges. Their HTTP responses can be new
        // even though the economy closed, so timestamps alone are insufficient.
        var selected = MarketLeague.Pick(leagues, (requested ?? "").Trim());
        if (selected == null || (!selected.IsCurrent &&
            !String.Equals(selected.Value, "Standard", StringComparison.OrdinalIgnoreCase) &&
            !String.Equals(selected.Value, "Hardcore", StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Choose an active trade league under Price check.");
        return selected.Value;
    }

    internal static async Task<CraftMarket> LoadAsync(string league, ScoutMarket scout,
        PriceFavoritesMarket exchange, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var leagues = await scout.GetLeagues(token).ConfigureAwait(false);
        var market = new CraftMarket(TradeLeague(leagues, league));
        try
        {
            var feed = await scout.ItemsAsync(market.League, true, token).ConfigureAwait(false);
            market.AddScout(feed.Data, feed.Stamp);
        }
        catch (IOException) { DebugLog.Write("Crafting", "Scout unavailable. Checking exchange prices."); }

        // Use the overlay's cached categories only for incomplete or expired Scout data.
        var catalog = ItemCatalog.Read("GroundItems.tsv").Where(row => row.Length == 2).ToLookup(
            row => row[0], row => row[1], StringComparer.OrdinalIgnoreCase);
        using (var limit = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            limit.CancelAfter(5000);
            foreach (string category in new[] { "Currency", "Ritual", "Forgemarks", "Essences", "Abyss", "Verisium", "Breach" })
            {
                if (limit.IsCancellationRequested) break;
                var needed = catalog[category];
                if (category == "Verisium") needed = needed.Where(name => name.EndsWith(" Alloy", StringComparison.Ordinal));
                if (category == "Breach") needed = needed.Where(name => name == "Adaptive Catalyst");
                if (needed.All(name => market.Price(name).HasValue)) continue;
                try
                {
                    var feed = await exchange.ExchangePricesAsync(category, market.League, limit.Token)
                        .ConfigureAwait(false);
                    if (feed != null)
                        foreach (var row in feed.Data)
                            market.Add(row.Key, row.Value, "poe.ninja", feed.Stamp);
                }
                catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); break; }
            }
        }
        token.ThrowIfCancellationRequested();
        return market;
    }

    internal void AddScout(MarketItem[] rows, MarketStamp stamp)
    {
        // Exact non-unique display names only. Never convert a price with an
        // exchange rate from a different feed or league.
        var items = rows.Where(row => row != null && !String.IsNullOrWhiteSpace(row.Text)
                && String.IsNullOrWhiteSpace(row.Name) && String.IsNullOrWhiteSpace(row.Type))
            .GroupBy(row => row.Text.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() == 1 && group.First().CurrentPrice > 0 && group.First().CurrentPrice < 1e15)
            .ToDictionary(group => group.Key, group => (decimal)group.First().CurrentPrice, StringComparer.OrdinalIgnoreCase);
        decimal divisor;
        if (!items.TryGetValue(Unit, out divisor) || divisor < 0.000000001m) return;
        foreach (var item in items)
            Add(item.Key, item.Value / divisor, "POE2 Scout", stamp);
    }

    internal void Add(string name, decimal amount, string source, MarketStamp stamp)
    {
        if (String.IsNullOrWhiteSpace(name) || amount <= 0 || amount > 1000000000000m || stamp == null) return;
        CraftQuote current;
        if (prices.TryGetValue(name, out current) && (current.Fresh ||
            (!stamp.FreshAt(DateTime.UtcNow) && current.SnapshotUtc >= stamp.SnapshotUtc))) return;
        prices[name] = new CraftQuote(amount, source, stamp);
    }
}

internal sealed class CraftBaseBand
{
    public decimal Exalted { get; set; }
    public int Listings { get; set; }
    public string Day { get; set; }
    public string From { get; set; }
}

internal sealed partial class BasePriceMarket
{
    internal Task<Dictionary<string, Dictionary<string, CraftBaseBand>>> CraftBasesAsync(
        string league, CancellationToken token)
    {
        string url = LeaguePage(league);
        return Task.Run(() => CraftBands(GetSnapshot(league, url, token), DateTime.UtcNow, token), token);
    }

    internal static Dictionary<string, Dictionary<string, CraftBaseBand>> ReadCraftBases(
        string html, string league, DateTime now)
    {
        return CraftBands(ParseSnapshot(html, league), now, CancellationToken.None);
    }

    private static Dictionary<string, Dictionary<string, CraftBaseBand>> CraftBands(
        Snapshot snapshot, DateTime now, CancellationToken token)
    {
        var bases = new Dictionary<string, Dictionary<string, CraftBaseBand>>(StringComparer.OrdinalIgnoreCase);
        token.ThrowIfCancellationRequested();
        if (snapshot.Failure != null || snapshot.AsOfDay > now.Date ||
            snapshot.AsOfDay < now.Date.AddDays(-2) || snapshot.WindowDays > 14) return bases;
        foreach (var group in NormalRows(snapshot).GroupBy(row => Field(row, "nameEn") as string,
            StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            if (String.IsNullOrWhiteSpace(group.Key) || group.Count() != 1) continue;
            var row = group.First();
            var bands = Field(row, "bands") as Dictionary<string, object>;
            if (bands == null || (row.ContainsKey("rarity") && !Same(Field(row, "rarity") as string, "normal"))) continue;
            var result = new Dictionary<string, CraftBaseBand>();
            foreach (string level in LevelBands)
            {
                // The latest listing for the name might be for a different level.
                // Use only the sample that contributed to this band's median.
                var values = Field(bands, level) as Dictionary<string, object>;
                DateTime day, from;
                decimal median;
                int count;
                if (values == null || !TryDate(Field(values, "latestDay"), out day)
                    || day > snapshot.AsOfDay || day < now.Date.AddDays(-2)
                    || !TryDate(Field(values, "priceFrom"), out from)
                    || from > day || from < snapshot.AsOfDay.AddDays(1 - snapshot.WindowDays)
                    || !TryAmount(Field(values, "medianEx"), out median)
                    || !TryCount(Field(values, "priceListings"), out count) || count < 5) continue;
                result[level] = new CraftBaseBand {
                    Exalted = median, Listings = count, Day = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    From = from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                };
            }
            if (result.Count > 0) bases[group.Key] = result;
        }
        return bases;
    }
}
