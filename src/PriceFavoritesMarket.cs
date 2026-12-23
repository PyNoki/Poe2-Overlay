using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed class FavoritePriceQuote
{
    public decimal? ChaosValue { get; set; }
    public decimal? ExaltedValue { get; set; }
    public int? Count { get; set; }
    public string Source { get; set; }
    public string SourceUrl { get; set; }
    public string Detail { get; set; }
    public DateTime RetrievedUtc { get; set; }
    public DateTime ExpiresUtc { get; set; }
    public DateTime? SourceUpdatedUtc { get; set; }
    public bool IsError { get; set; }
}

internal sealed class PriceFavoritesMarket
{
    private const string BaseUrl = "https://poe.ninja/poe2/api/economy/";
    private const string Tablets = "stash/current/item/overview?type=PrecursorTablets";
    private const string Currency = "exchange/current/overview?type=Currency";
    private const string Source = "poe.ninja";
    private const int PayloadLimit = 1024 * 1024;
    private static readonly TimeSpan RefreshWindow = TimeSpan.FromMinutes(5);
    private readonly object cacheLock = new object();
    private readonly Dictionary<string, FeedSnapshot> cache = new Dictionary<string, FeedSnapshot>();

    // Use the same conditional requests, market quotes and league cache as Price favorites.
    internal async Task<MarketSnapshot<Dictionary<string, decimal>>> ExchangePricesAsync(string category, string league,
        CancellationToken token)
    {
        bool uniques = category.StartsWith("Unique", StringComparison.Ordinal);
        string feed = (uniques ? "stash/current/item/overview?type=" : "exchange/current/overview?type=")
            + Uri.EscapeDataString(category);
        FeedSnapshot previous;
        lock (cacheLock)
            cache.TryGetValue(FeedUrl(feed, league), out previous);
        FeedSnapshot snapshot;
        try
        {
            // Even when the network time budget runs out, other categories can
            // still have a current price from a completed request.
            DateTime now = DateTime.UtcNow;
            snapshot = previous != null && previous.Data != null &&
                previous.ExpiresUtc > now && previous.Stamp.FreshAt(now)
                ? previous : await FetchAsync(feed, league, token, true).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (previous == null || (previous.Data == null && previous.LastGood == null))
                throw;
            snapshot = null;
        }
        bool failed = snapshot == null || snapshot.Data == null;
        if (failed)
            snapshot = previous == null ? null : previous.LastGood ?? previous;
        if (snapshot == null || snapshot.Data == null)
        {
            if (feed == Currency)
                DebugLog.Write("Market", "Exchange currency prices unavailable. No cached prices.");
            return null;
        }
        decimal? ex = ConvertPrice(1m, snapshot.Data.core, "exalted");
        decimal? div = ConvertPrice(1m, snapshot.Data.core, "divine");
        var prices = RewardPrices(snapshot.Data, uniques);
        if (feed == Currency)
        {
            string state = failed ? "cached after failed refresh" :
                snapshot.Stamp.FreshAt(DateTime.UtcNow) ? "fresh" : "stale";
            DebugLog.Write("Market", "Exchange currency prices=" + prices.Count + " (" + state + ").");
        }
        return new MarketSnapshot<Dictionary<string, decimal>>(prices,
            failed ? snapshot.Stamp.FailedRefresh() : snapshot.Stamp, div > 0 ? ex / div : null);
    }

    private static Dictionary<string, decimal> RewardPrices(EconomyFeed data, bool uniques)
    {
        // The exchange uses an item catalogue. Unique listings put the name on
        // each line and also include upgraded versions with identical names.
        var rows = uniques
            ? from line in data.lines
              where line != null && !String.IsNullOrWhiteSpace(line.name) && !line.corrupted
                  && !String.IsNullOrWhiteSpace(line.baseType)
                  && !line.baseType.StartsWith("Runemastered ", StringComparison.OrdinalIgnoreCase)
                  && !line.baseType.StartsWith("Runeforged ", StringComparison.OrdinalIgnoreCase)
              select new { Name = line.name, Line = line }
            : from item in data.items ?? new FeedItem[0]
              where item != null && !String.IsNullOrWhiteSpace(item.name) && !String.IsNullOrEmpty(item.id)
              join line in data.lines.Where(l => l != null) on item.id equals line.id
              select new { Name = item.name, Line = line };
        var prices = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in rows.GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (group.Count() != 1)
                continue;
            var line = group.First().Line;
            if (!(line.primaryValue > 0) || (uniques && (!(line.listingCount > 0) || !String.IsNullOrWhiteSpace(line.variant))))
                continue;
            decimal? value = ConvertPrice(line.primaryValue.Value, data.core, "exalted");
            if (value > 0)
                prices[group.Key] = value.Value;
        }
        return prices;
    }

    public async Task<Dictionary<PriceFavorite, FavoritePriceQuote>> CheckAsync(IEnumerable<PriceFavorite> favorites,
        string league, CancellationToken cancellationToken)
    {
        PriceFavorite[] entries = favorites.Where(item => item != null && !String.IsNullOrWhiteSpace(item.Name)
            && (item.Kind == PriceFavoriteKind.Currency || IsTablet(item))).ToArray();
        var feeds = new Dictionary<string, FeedSnapshot>();
        foreach (PriceFavorite item in entries)
        {
            string feed = item.Kind == PriceFavoriteKind.Currency ? Currency : Tablets;
            if (!feeds.ContainsKey(feed))
                feeds.Add(feed, await FetchAsync(feed, league, cancellationToken).ConfigureAwait(false));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var quotes = new Dictionary<PriceFavorite, FavoritePriceQuote>();
        foreach (PriceFavorite item in entries)
        {
            bool currency = item.Kind == PriceFavoriteKind.Currency;
            string feed = currency ? Currency : Tablets;
            FeedSnapshot snapshot = feeds[feed];
            quotes[item] = Quote(item, currency, snapshot, FeedUrl(feed, league));
        }
        return quotes;
    }

    public async Task<PriceFavorite[]> GetChoicesAsync(string league, CancellationToken cancellationToken)
    {
        var currency = await CatalogFeed(Currency, league, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var tablets = await CatalogFeed(Tablets, league, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var choices = new List<PriceFavorite>();
        if (currency.Data != null)
            choices.AddRange(CurrencyItems(currency.Data).Select(item => new PriceFavorite
            {
                Kind = PriceFavoriteKind.Currency, Name = item.name, TradeId = item.id
            }));
        if (tablets.Data != null)
            choices.AddRange(tablets.Data.lines.Where(row => row != null && !String.IsNullOrWhiteSpace(row.baseType)
                && !String.IsNullOrWhiteSpace(row.variant) && !row.corrupted)
                .Select(row => new PriceFavorite { Kind = PriceFavoriteKind.BaseItem, Name = row.baseType, Rarity = row.variant }));
        return choices.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static bool IsTablet(PriceFavorite favorite)
    {
        return favorite.Kind == PriceFavoriteKind.BaseItem && favorite.Name != null
            && favorite.Name.EndsWith(" Tablet", StringComparison.OrdinalIgnoreCase);
    }

    private static string FeedUrl(string feed, string league)
    {
        return BaseUrl + feed + "&league=" + Uri.EscapeDataString((league ?? "").Trim());
    }

    private static FavoritePriceQuote Quote(PriceFavorite item, bool currency, FeedSnapshot snapshot, string sourceUrl)
    {
        var quote = new FavoritePriceQuote
        {
            Source = Source,
            SourceUrl = sourceUrl,
            RetrievedUtc = snapshot.RetrievedUtc,
            ExpiresUtc = snapshot.Stamp == null ? DateTime.MinValue : snapshot.Stamp.FreshUntilUtc,
            SourceUpdatedUtc = snapshot.UpdatedUtc,
            IsError = snapshot.Data == null,
            Detail = snapshot.Error
        };
        if (snapshot.Data == null)
            return quote;

        EconomyFeed data = snapshot.Data;
        FeedLine[] matches;
        if (currency)
        {
            string[] currencyIds = CurrencyItems(data).Where(row => Same(row.name, item.Name)
                && (String.IsNullOrWhiteSpace(item.TradeId) || Same(row.id, item.TradeId)
                    || Same(row.detailsId, item.TradeId)))
                .Select(row => row.id).ToArray();
            matches = data.lines.Where(row => row != null && currencyIds.Any(id => Same(row.id, id))).Take(2).ToArray();
        }
        else
        {
            string rarity = String.IsNullOrWhiteSpace(item.Rarity) ? "Normal" : item.Rarity;
            matches = data.lines.Where(row => row != null && Same(row.baseType, item.Name)
                && Same(row.variant, rarity) && !row.corrupted).Take(2).ToArray();
        }

        FeedLine match = matches.Length == 1 ? matches[0] : null;
        if (match == null || !match.primaryValue.HasValue || match.primaryValue <= 0)
        {
            quote.Detail = matches.Length > 1 ? "The source returned several matching variants."
                : "The source has no price for this exact item.";
            return quote;
        }

        quote.ChaosValue = ConvertPrice(match.primaryValue.Value, data.core, "chaos");
        quote.ExaltedValue = ConvertPrice(match.primaryValue.Value, data.core, "exalted");
        quote.Count = currency ? null : match.listingCount;
        quote.Detail = currency ? "Currency Exchange estimate" : "Listing estimate";
        if (!quote.ChaosValue.HasValue && !quote.ExaltedValue.HasValue)
            quote.Detail = "The source did not provide a Chaos or Exalted conversion rate.";
        return quote;
    }

    private static decimal? ConvertPrice(decimal amount, FeedCore core, string currency)
    {
        if (core == null)
            return null;
        if (Same(core.primary, currency))
            return amount;
        decimal rate;
        return core.rates != null && core.rates.TryGetValue(currency, out rate) && rate > 0 ? amount * rate : (decimal?)null;
    }

    private static IEnumerable<FeedItem> CurrencyItems(EconomyFeed feed)
    {
        return (feed.items ?? new FeedItem[0]).Concat(feed.core == null ? new FeedItem[0] : feed.core.items ?? new FeedItem[0])
            .Where(item => item != null && !String.IsNullOrWhiteSpace(item.name) && !String.IsNullOrWhiteSpace(item.id))
            .GroupBy(item => item.id, StringComparer.OrdinalIgnoreCase).Select(group => group.First());
    }

    private static bool Same(string left, string right)
    {
        return String.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }

    private Task<FeedSnapshot> CatalogFeed(string feed, string league, CancellationToken cancellationToken)
    {
        lock (cacheLock)
        {
            FeedSnapshot snapshot;
            if (!String.IsNullOrWhiteSpace(league) && cache.TryGetValue(FeedUrl(feed, league), out snapshot)
                && snapshot.Data != null && snapshot.RetrievedUtc.Add(RefreshWindow) > DateTime.UtcNow)
                return Task.FromResult(snapshot);
        }
        return FetchAsync(feed, league, cancellationToken);
    }

    private Task<FeedSnapshot> FetchAsync(string feed, string league, CancellationToken cancellationToken,
        bool expedition = false)
    {
        return Task.Run(delegate
        {
            if (String.IsNullOrWhiteSpace(league))
                return FeedSnapshot.Failed("Select a league to check prices.");
            string url = FeedUrl(feed, league);
            FeedSnapshot previous;
            lock (cacheLock)
            {
                DateTime now = DateTime.UtcNow;
                if (cache.TryGetValue(url, out previous) && previous.ExpiresUtc > now &&
                    (!expedition || previous.Data == null || previous.Stamp.FreshAt(now)))
                    return previous;
            }

            string source = feed == Currency ? "Exchange currency" : "Exchange";
            try
            {
                FeedSnapshot snapshot = Download(url, previous, cancellationToken, source);
                lock (cacheLock)
                {
                    if (!snapshot.CanStore)
                    {
                        cache.Remove(url);
                        return snapshot;
                    }
                    if (cache.Count >= 16)
                        cache.Clear();
                    cache[url] = snapshot;
                }
                return snapshot;
            }
            catch (WebException ex)
            {
                var response = ex.Response as HttpWebResponse;
                if (response != null)
                {
                    using (response)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        DebugLog.Error("Market", source + " HTTP " + (int)response.StatusCode, ex);
                        if ((int)response.StatusCode == 429)
                        {
                            FeedSnapshot limited = FeedSnapshot.Failed("The price source asked Poe2 Overlay to wait before refreshing.");
                            limited.ExpiresUtc = DateTime.UtcNow.Add(RetryDelay(response.Headers["Retry-After"]));
                            if (previous != null)
                                limited.LastGood = previous.Data != null ? previous : previous.LastGood;
                            lock (cacheLock)
                                cache[url] = limited;
                            return limited;
                        }
                    }
                }
                cancellationToken.ThrowIfCancellationRequested();
                if (response == null)
                    DebugLog.Error("Market", source + " request failed. " + ex.Status, ex);
                return FeedSnapshot.Failed("The price source could not be reached.");
            }
            catch (ObjectDisposedException) { cancellationToken.ThrowIfCancellationRequested(); throw; }
            catch (IOException ex)
            {
                cancellationToken.ThrowIfCancellationRequested();
                DebugLog.Error("Market", source + " response could not be read.", ex);
                return FeedSnapshot.Failed("The price source returned unreadable data.");
            }
        }, cancellationToken);
    }

    private static FeedSnapshot Download(string url, FeedSnapshot previous, CancellationToken cancellationToken, string source)
    {
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.UserAgent = AppInfo.UserAgent;
        request.Accept = "application/json";
        request.Timeout = 8000;
        request.ReadWriteTimeout = 8000;
        request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        request.AllowAutoRedirect = false;
        if (previous != null && !String.IsNullOrEmpty(previous.ETag))
            request.Headers[HttpRequestHeader.IfNoneMatch] = previous.ETag;

        using (cancellationToken.Register(request.Abort))
        using (HttpWebResponse response = GetResponse(request))
        {
            DebugLog.Write("Market", source + " HTTP " + (int)response.StatusCode);
            DateTime now = DateTime.UtcNow;
            string cacheControl = response.Headers[HttpResponseHeader.CacheControl] ?? "";
            bool canStore = !HasCacheDirective(cacheControl, "no-store");
            TimeSpan lifetime = CacheLifetime(response, cacheControl);
            bool unchanged = response.StatusCode == HttpStatusCode.NotModified && previous != null && previous.Data != null;
            string etag = response.Headers[HttpResponseHeader.ETag];
            bool sameVersion = unchanged || (previous != null && !String.IsNullOrEmpty(etag) && previous.ETag == etag);
            var stamp = MarketStamp.Read(response.Headers, now, sameVersion ? previous.Stamp : null);
            if (unchanged)
                return new FeedSnapshot { Data = previous.Data, ETag = previous.ETag, RetrievedUtc = now,
                    UpdatedUtc = previous.UpdatedUtc, ExpiresUtc = now.Add(lifetime), CanStore = canStore, Stamp = stamp };
            if (response.StatusCode != HttpStatusCode.OK)
                throw new IOException("Unexpected price response.");

            EconomyFeed data;
            try
            {
                using (var reader = new StreamReader(response.GetResponseStream()))
                {
                    var buffer = new char[PayloadLimit + 1];
                    int length = reader.ReadBlock(buffer, 0, buffer.Length);
                    if (length > PayloadLimit)
                        throw new IOException("Price response exceeds download limit.");
                    data = new JavaScriptSerializer { MaxJsonLength = PayloadLimit }
                        .Deserialize<EconomyFeed>(new string(buffer, 0, length));
                }
            }
            catch (ArgumentException ex) { throw new IOException("Invalid price data.", ex); }
            catch (InvalidOperationException ex) { throw new IOException("Invalid price data.", ex); }
            if (data == null || data.lines == null)
                throw new IOException("Price response has no item rows.");

            DateTime updated;
            return new FeedSnapshot
            {
                Data = data,
                Stamp = stamp,
                ETag = etag,
                RetrievedUtc = now,
                UpdatedUtc = ParseHttpDate(response.Headers[HttpResponseHeader.LastModified], out updated) ? updated : (DateTime?)null,
                ExpiresUtc = now.Add(lifetime),
                CanStore = canStore
            };
        }
    }

    private static bool HasCacheDirective(string control, string directive)
    {
        return Regex.IsMatch(control, @"(?:^|,)\s*" + directive + @"\b", RegexOptions.IgnoreCase);
    }

    private static TimeSpan CacheLifetime(HttpWebResponse response, string control)
    {
        if (HasCacheDirective(control, "no-cache"))
            return TimeSpan.Zero;
        var match = Regex.Match(control, @"(?:^|,)\s*max-age=(\d+)", RegexOptions.IgnoreCase);
        int seconds;
        int age;
        if (match.Success && Int32.TryParse(match.Groups[1].Value, out seconds))
            return TimeSpan.FromSeconds(Math.Max(0, seconds - (Int32.TryParse(response.Headers[HttpResponseHeader.Age], out age) ? age : 0)));
        return RefreshWindow;
    }

    private static TimeSpan RetryDelay(string value)
    {
        int seconds;
        if (Int32.TryParse(value, out seconds) && seconds > 0)
            return TimeSpan.FromSeconds(seconds);
        DateTime retryAt;
        return ParseHttpDate(value, out retryAt) && retryAt > DateTime.UtcNow ? retryAt - DateTime.UtcNow : RefreshWindow;
    }

    private static bool ParseHttpDate(string value, out DateTime date)
    {
        return DateTime.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out date);
    }

    private static HttpWebResponse GetResponse(HttpWebRequest request)
    {
        try { return (HttpWebResponse)request.GetResponse(); }
        catch (WebException ex)
        {
            var response = ex.Response as HttpWebResponse;
            if (response != null && response.StatusCode == HttpStatusCode.NotModified)
                return response;
            throw;
        }
    }

    private sealed class FeedSnapshot
    {
        public MarketStamp Stamp { get; set; }
        public FeedSnapshot LastGood { get; set; }
        public EconomyFeed Data { get; set; }
        public string ETag { get; set; }
        public DateTime ExpiresUtc { get; set; }
        public DateTime RetrievedUtc { get; set; }
        public DateTime? UpdatedUtc { get; set; }
        public bool CanStore { get; set; }
        public string Error { get; set; }

        public static FeedSnapshot Failed(string message)
        {
            return new FeedSnapshot { Error = message, RetrievedUtc = DateTime.UtcNow };
        }
    }

    private sealed class EconomyFeed
    {
        public FeedCore core { get; set; }
        public FeedLine[] lines { get; set; }
        public FeedItem[] items { get; set; }
    }

    private sealed class FeedCore
    {
        public string primary { get; set; }
        public Dictionary<string, decimal> rates { get; set; }
        public FeedItem[] items { get; set; }
    }

    private sealed class FeedItem
    {
        public string id { get; set; }
        public string name { get; set; }
        public string detailsId { get; set; }
    }

    private sealed class FeedLine
    {
        public string id { get; set; }
        public string name { get; set; }
        public string baseType { get; set; }
        public string variant { get; set; }
        public bool corrupted { get; set; }
        public decimal? primaryValue { get; set; }
        public int? listingCount { get; set; }
    }
}
