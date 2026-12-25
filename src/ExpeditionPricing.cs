using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

// Preserve older XML settings on save. This type is never used for pricing.
public sealed class ExpeditionPrice
{
    public string League { get; set; }
    public string Name { get; set; }
    public decimal Exalted { get; set; }
}

internal sealed class ExpeditionResult
{
    public ExpeditionRow Row;
    public string Name, Source;
    public int Quantity;
    public decimal? Total;
    // A Verisium Pile has no displayed count. Its unit quote is useful,
    // but never enters stack totals, winners or ties.
    public bool UnitOnly;
    public decimal? UnitPrice;
    public string GemKind;
    public int? GemLevel;
    public int Sellers;
    public string Lookup;
    public bool Checking { get { return Lookup == "Queued" || Lookup == "Checking"; } }
    public bool NeedsListings
    {
        get
        {
            return Row.Ritual == null && Quantity == 1 && GemKind != null &&
                (!Total.HasValue || Stale) && RuneshapeCatalog.IsNamedGem(Name);
        }
    }
    public string PriceName { get { return UnitOnly ? "Verisium" : Name; } }
    public decimal? DivineTotal;
    public decimal? ExaltedPerDivine;
    public bool Best, Stale;
    public DateTime? CheckedUtc;
    public DateTime? ExpiresUtc;
}

// Only market quotes from the selected league can enter a scan.
internal sealed class ExpeditionPricing
{
    private sealed class Quote
    {
        public string Name, Source;
        public decimal Unit;
        public MarketStamp Stamp;
        public decimal? ExaltedPerDivine;
    }

    private readonly Dictionary<string, Quote> prices = new Dictionary<string, Quote>();
    public readonly string League;
    public readonly ExpeditionRow[] Rows;

    internal ExpeditionPricing(string league, ExpeditionRow[] rows)
    {
        League = league;
        Rows = rows;
        prices.Add(Key("Exalted Orb"), new Quote { Name = "Exalted Orb", Unit = 1, Source = "Exchange unit" });
    }

    internal static async Task<ExpeditionPricing> LoadAsync(string league, ExpeditionRow[] rows,
        ScoutMarket scout, PriceFavoritesMarket exchange, CancellationToken token)
    {
        if (String.IsNullOrWhiteSpace(league))
        {
            MarketLeague trade = MarketLeague.Pick(await scout.GetLeagues(token).ConfigureAwait(false), "");
            if (trade == null)
            {
                DebugLog.Write("Market", "Automatic league selection failed. No current trade league.");
                throw new IOException("No current trade league was found.");
            }
            league = trade.Value;
        }
        token.ThrowIfCancellationRequested();
        var snapshot = new ExpeditionPricing(league, rows);
        try
        {
            var feed = await scout.ItemsAsync(league, true, token).ConfigureAwait(false);
            snapshot.AddScout(feed.Data, feed.Stamp);
            DebugLog.Write("Market", "Scout supplied " + feed.Data.Length + " rows, " +
                (feed.Stamp.FreshAt(DateTime.UtcNow) ? "fresh." : "stale."));
        }
        catch (IOException) { DebugLog.Write("Market", "Scout unavailable. Trying exchange prices."); }
        token.ThrowIfCancellationRequested();

        // Prefer the dedicated charm listings even when Scout has a price.
        // For other items only seek an alternative for missing or stale data.
        var categories = rows.Select(Parse).Where(r => (r.Quantity > 0 || r.UnitOnly) &&
                !(r.GemKind != null && RuneshapeCatalog.IsNamedGem(r.Name)) &&
                (r.Row.Ritual == null || (!r.Row.Ritual.Unpriced && !r.Row.Ritual.Verify)) &&
                ((r.Row.Ritual != null && r.Row.Ritual.IsCharm) || !snapshot.HasFresh(r.PriceName)))
            .Select(r => r.Row.Ritual != null ? r.Row.Ritual.Fallback() : ExchangeCategory(r.PriceName))
            .Where(c => c != null).Distinct().OrderByDescending(c => c == "UniqueCharms").ToArray();
        if (categories.Length > 0)
            DebugLog.Write("Market", "Exchange categories=" + categories.Length +
                (categories.Contains("Currency") ? " including currency." : " excluding currency."));
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            timeout.CancelAfter(5000);
            foreach (string category in categories)
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    var values = await exchange.ExchangePricesAsync(category, league, timeout.Token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (values != null)
                        foreach (var item in values.Data)
                            snapshot.Add(item.Key, item.Value, "poe.ninja", values.Stamp, values.ExaltedPerDivine,
                                category == "UniqueCharms");
                }
                catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); }
            }
            if (timeout.IsCancellationRequested && !token.IsCancellationRequested)
                DebugLog.Write("Market", "Exchange lookup timed out after 5 seconds. Prices may be incomplete.");
        }
        return snapshot;
    }

    internal static string ExchangeCategory(string name)
    {
        string key = Key(name);
        if (key.Length == 0 || key.Contains("random") || key.Contains("uniqueitem") || key.EndsWith("boon"))
            return null;
        // A named Kalguuran gem can contain "Runes" or "Verisium".
        if (RuneshapeCatalog.IsNamedGem(name)) return "Expedition";
        // The local catalogue groups these families under Expedition, but
        // poe.ninja publishes their exchange quotes in separate feeds.
        if (key.EndsWith("saga")) return "Ritual";
        if (key.StartsWith("emergent")) return "Runes";
        string known = RuneshapeCatalog.Category(key);
        if (known == "Expedition" && key.StartsWith("carved")) return "Idols";
        if (known != null) return known;
        // Named outliers in the exchange catalogue, including runes whose
        // titles have no "rune" suffix. These are categories, never prices.
        switch (key)
        {
            case "astridscreativity": case "cadigansepiphany": case "kolrshunt":
            case "medvedstending": case "serlestriumph": case "thrudsmight":
            case "uhtredssidereus": case "voranascarnage": case "katlasgloom":
                return "Runes";
            case "trickstersshard": return "LineageSupportGems";
            case "coredestabiliser": case "crystallisedcorruption": case "vaalsiphoner":
            case "cryptickey": case "scrollofwisdom": return "Currency";
        }
        if (key.StartsWith("uncut")) return "UncutGems";
        if (key.StartsWith("omenof") || key.StartsWith("idolof") ||
            key == "anaudiencewiththeking" || key == "petitionsplinter") return "Ritual";
        if (key.Contains("flux") || key.Contains("logbook")) return "Expedition";
        if (key.Contains("alloy") || key.Contains("verisium") || key.Contains("crest") || key.EndsWith("ore"))
            return "Verisium";
        if (key.Contains("rune") || key.Contains("aldur")) return "Runes";
        if (key.Contains("orb") || key.Contains("shard") || key.EndsWith("bauble") || key.EndsWith("prism")
            || key.EndsWith("scrap") || key.EndsWith("whetstone") || key.EndsWith("etcher")
            || key.EndsWith("lock") || key.EndsWith("infuser") || key.StartsWith("mirror")) return "Currency";
        return "LineageSupportGems";
    }

    private bool HasFresh(string name)
    {
        Quote existing;
        return prices.TryGetValue(Key(name), out existing) &&
            (existing.Stamp == null || existing.Stamp.FreshAt(DateTime.UtcNow));
    }

    // Trade uses short currency identifiers. Never combine league snapshots
    // or apply an expired exchange rate to a new listing.
    internal decimal? ConvertAsk(string currency, decimal amount, ref DateTime expiry)
    {
        if (amount <= 0 || amount > 1000000000m) return null;
        string name;
        switch (currency)
        {
            case "exalted": return amount;
            case "divine": name = "Divine Orb"; break;
            case "chaos": name = "Chaos Orb"; break;
            case "regal": name = "Regal Orb"; break;
            case "alch": name = "Orb of Alchemy"; break;
            case "annul": name = "Orb of Annulment"; break;
            case "vaal": name = "Vaal Orb"; break;
            case "greater-exalted": name = "Greater Exalted Orb"; break;
            case "perfect-exalted": name = "Perfect Exalted Orb"; break;
            default: return null;
        }
        Quote quote;
        if (!prices.TryGetValue(Key(name), out quote) || !quote.Stamp.FreshAt(DateTime.UtcNow)) return null;
        if (expiry > quote.Stamp.FreshUntilUtc) expiry = quote.Stamp.FreshUntilUtc;
        return quote.Unit * amount;
    }

    internal void AddScout(MarketItem[] items, MarketStamp stamp)
    {
        // Scout can quote different leagues in different currencies. Normalize using the same snapshot.
        MarketItem[] valid = items.Where(i => i != null && i.CurrentPrice > 0 && i.CurrentPrice < 1e15 &&
            !RitualItem.Upgraded(i.Type)).ToArray();
        var exalted = valid.Where(i => String.Equals(i.Text, "Exalted Orb", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (exalted.Length != 1 || exalted[0].CurrentPrice < 1e-9)
        {
            DebugLog.Write("Market", "Scout prices skipped. Missing or ambiguous currency conversion rate.");
            return;
        }
        decimal divisor = (decimal)exalted[0].CurrentPrice;
        var divine = valid.Where(i => String.Equals(i.Text, "Divine Orb", StringComparison.OrdinalIgnoreCase)).ToArray();
        decimal? rate = divine.Length == 1 ? (decimal)divine[0].CurrentPrice / divisor : (decimal?)null;
        var byName = valid.ToLookup(i => Key(String.IsNullOrWhiteSpace(i.Name) ? i.Text : i.Name));
        foreach (var group in byName)
        {
            // Multiple bases or variants with the same display name need a manual check.
            if (group.Count() != 1)
                continue;
            var item = group.First();
            decimal unit = (decimal)item.CurrentPrice / divisor;
            Add(String.IsNullOrWhiteSpace(item.Name) ? item.Text : item.Name, unit, "POE2 Scout", stamp, rate);
            // The renamed rune kept its trade ID (rune-of-acrobatics).
            // Some Scout snapshots still label it with the pre-1.0 name.
            if (group.Key == "runeofacrobatics" && !byName.Contains("runeofliberation"))
                Add("Rune of Liberation", unit, "POE2 Scout", stamp, rate);
        }
    }

    internal void Add(string name, decimal unit, string source, MarketStamp stamp, decimal? rate = null,
        bool preferred = false)
    {
        string key = Key(name);
        if (key.Length == 0 || stamp == null || unit <= 0 || unit > 1000000000000m)
            return;
        Quote current;
        if (prices.TryGetValue(key, out current))
        {
            if (current.Stamp == null)
                return; // One Exalted Orb always equals one ex.
            DateTime now = DateTime.UtcNow;
            if ((current.Stamp.FreshAt(now) && !(preferred && stamp.FreshAt(now))) ||
                (!stamp.FreshAt(now) && current.Stamp.SnapshotUtc >= stamp.SnapshotUtc))
                return;
        }
        prices[key] = new Quote { Name = name, Unit = unit, Source = source, Stamp = stamp, ExaltedPerDivine = rate };
    }

    // Normalize punctuation, diacritics, spaces and OCR ligatures, never tier, level or quantity.
    internal static string Key(string text)
    {
        string plain = NormalizeName(text).Normalize(NormalizationForm.FormKD);
        return new string(plain.Where(Char.IsLetterOrDigit).Select(Char.ToLowerInvariant).ToArray());
    }

    private static string NormalizeName(string text)
    {
        string name = Regex.Replace((text ?? "").Replace('’', '\'').Replace('‘', '\'').Trim(), @"\s+", " ");
        name = Regex.Replace(name, @"^(?:skill|support|spirit|lineage support)(?: gem)?\s*[:\-]\s*", "",
            RegexOptions.IgnoreCase);
        // The game puts the level before a colon, market feeds put it after the item.
        Match level = Regex.Match(name, @"^(?:(?:skill|support|spirit)(?: gem)?\s+)?(?:level|lvl|lv)\.?\s*(\d{1,2})\s*[:\-]?\s+(.+)$",
            RegexOptions.IgnoreCase);
        if (level.Success)
            name = level.Groups[2].Value + " (Level " + level.Groups[1].Value + ")";
        return Regex.Replace(name, @"\s*[\(\[]?\s*(?:level|lvl|lv)\.?\s*(\d{1,2})\s*[\)\]]?$",
            " (Level $1)", RegexOptions.IgnoreCase).Trim();
    }

    internal static ExpeditionResult Parse(ExpeditionRow row)
    {
        if (row.Ritual != null)
            return row.Ritual.Result(row);
        string text = row.Text;
        int count = 1;
        Match prefix = Regex.Match(text, @"^([0-9Il|]{1,5})\s*[xX×]\s*(.+)$");
        Match suffix = Regex.Match(text, @"^(.+?)\s+[xX×]\s*(\d{1,5})$");
        if (prefix.Success)
        {
            string number = prefix.Groups[1].Value.Replace('l', '1').Replace('I', '1').Replace('|', '1');
            count = Int32.Parse(number, CultureInfo.InvariantCulture);
            text = prefix.Groups[2].Value;
        }
        else if (suffix.Success)
        {
            count = Int32.Parse(suffix.Groups[2].Value, CultureInfo.InvariantCulture);
            text = suffix.Groups[1].Value;
        }
        else if (Regex.IsMatch(text, @"^\d+\s+|^[xX×]\s+"))
            count = 0;
        string name = NormalizeName(text);
        string kind = RuneshapeCatalog.Kind(text);
        if (kind == null && (RuneshapeCatalog.IsNamedGem(name) ||
            (name.StartsWith("Uncut ", StringComparison.OrdinalIgnoreCase) && name.Contains("Gem"))))
            kind = "Gem";
        var level = RuneshapeCatalog.LevelSuffix.Match(name);
        bool pile = String.Equals(name, "Verisium Pile", StringComparison.OrdinalIgnoreCase);
        return new ExpeditionResult
        {
            Row = row, Name = name, Quantity = pile ? 0 : count, Source = "No price",
            UnitOnly = pile, GemKind = kind, GemLevel = kind != null && level.Success
                ? Int32.Parse(level.Groups[1].Value, CultureInfo.InvariantCulture) : (int?)null
        };
    }

    internal ExpeditionResult[] Evaluate()
    {
        DateTime now = DateTime.UtcNow;
        var results = Rows.Select(Parse).ToArray();
        foreach (var result in results)
        {
            if (result.Row.Ritual != null && (result.Row.Ritual.Verify || result.Row.Ritual.Unpriced))
                continue;
            string key = Key(result.PriceName);
            if (key.Length == 0 || (result.Quantity <= 0 && !result.UnitOnly))
            {
                result.Source = "Unreadable";
                continue;
            }
            Quote price;
            if (prices.TryGetValue(key, out price))
            {
                result.Source = price.Source;
                result.UnitPrice = price.Unit;
                if (!result.UnitOnly)
                {
                    result.Name = price.Name;
                    result.Total = price.Unit * result.Quantity;
                }
                result.ExaltedPerDivine = price.ExaltedPerDivine;
                if (price.ExaltedPerDivine >= 1 && result.Total >= price.ExaltedPerDivine)
                    result.DivineTotal = result.Total / price.ExaltedPerDivine;
                if (price.Stamp != null)
                {
                    result.Stale = !price.Stamp.FreshAt(now);
                    result.CheckedUtc = price.Stamp.CheckedUtc;
                    result.ExpiresUtc = price.Stamp.FreshUntilUtc;
                }
            }
        }
        Rank(results);
        return results;
    }

    internal static bool Expire(ExpeditionResult[] results, DateTime now)
    {
        bool changed = false;
        foreach (var row in results)
        {
            if (!row.Stale && (row.ExpiresUtc <= now || row.CheckedUtc > now))
            {
                row.Stale = true;
                changed = true;
            }
        }
        if (changed)
            Rank(results);
        return changed;
    }

    internal static void Rank(ExpeditionResult[] results)
    {
        foreach (var row in results)
            row.Best = false;
        if (results.Any(r => r.Checking)) return;
        var priced = results.Where(r => r.Total.HasValue && !r.Stale && r.Sellers != 1).ToArray();
        if (priced.Length >= 2)
        {
            decimal? max = priced.Max(r => r.Total);
            foreach (var r in priced)
                r.Best = r.Total == max;
        }
    }
}
