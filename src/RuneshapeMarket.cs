using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

// A single, manually requested Runeshape scan. There is no market polling.
// Only recognized cut gems on this screen can enter the listing queue.
internal sealed class RuneshapeMarket
{
    private const string Trade = "https://www.pathofexile.com/api/trade2/";
    private const int MaxCharacters = 1500000;
    private readonly TradeLimits limits = new TradeLimits();
    private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
    private readonly Dictionary<string, Estimate> cache = new Dictionary<string, Estimate>();
    private readonly Func<string, string, CancellationToken, Reply> send;
    private DateTime holdUntil;

    internal RuneshapeMarket(Func<string, string, CancellationToken, Reply> transport = null)
    {
        send = transport ?? Download;
    }

    internal static string SearchBody(string term, int? level, bool gem)
    {
        var query = new Dictionary<string, object> {
            { "status", new { option = "available" } }, { "type", term },
            { "stats", new[] { new { type = "and", filters = new object[0] } } }
        };
        if (gem)
        {
            var filters = new Dictionary<string, object> { { "corrupted", new { option = "false" } } };
            if (level.HasValue) filters["gem_level"] = new { min = level.Value, max = level.Value };
            query["filters"] = new { misc_filters = new { filters } };
        }
        return new JavaScriptSerializer().Serialize(new { query, sort = new { price = "asc" } });
    }

    internal sealed class Reply
    {
        public NameValueCollection Headers;
        public int Status;
        public string Json;
    }

    internal sealed class Estimate
    {
        internal decimal? Unit;
        internal int Sellers;
        internal DateTime Checked, Expires;
        internal string Reason;
        internal bool NoCache;

        internal void Apply(ExpeditionResult result)
        {
            result.Lookup = Reason;
            if (!Unit.HasValue) return;
            result.Sellers = Sellers;
            result.Source = "Trade · " + Sellers;
            result.UnitPrice = Unit;
            result.Total = Unit * result.Quantity;
            result.Stale = Checked > DateTime.UtcNow || Expires <= DateTime.UtcNow;
            result.CheckedUtc = Checked;
            result.ExpiresUtc = Expires;
        }
    }

    private sealed class Search
    {
        public string id { get; set; }
        public string[] result { get; set; }
    }

    private sealed class Page { public Entry[] result { get; set; } }
    private sealed class Entry
    {
        public Item item { get; set; }
        public Listing listing { get; set; }
    }
    private sealed class Item
    {
        public string baseType { get; set; }
        public string typeLine { get; set; }
        public string league { get; set; }
        public bool corrupted { get; set; }
        public Property[] properties { get; set; }
    }
    private sealed class Property
    {
        public string name { get; set; }
        public object[][] values { get; set; }
    }
    private sealed class Listing
    {
        public Seller account { get; set; }
        public Price price { get; set; }
    }
    private sealed class Seller { public string name { get; set; } }
    private sealed class Price
    {
        public string currency { get; set; }
        public decimal amount { get; set; }
    }

    // Consume up to ten listings. Keep one low ask per seller. Reject
    // mismatched items even when the server returned the requested query ID.
    internal static Estimate ReadPage(string json, ExpeditionPricing prices, string term, int? level,
        DateTime now, DateTime expires)
    {
        var page = Decode<Page>(json);
        if (page.result == null) throw new InvalidDataException();
        var sellers = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        bool missingRate = false;
        foreach (var row in page.result.Take(10))
        {
            if (row == null || row.item == null || row.listing == null ||
                row.listing.account == null || row.listing.price == null || row.item.corrupted ||
                String.IsNullOrWhiteSpace(row.listing.account.name) ||
                !String.Equals(row.item.league, prices.League, StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(row.item.baseType ?? row.item.typeLine, term, StringComparison.OrdinalIgnoreCase))
                continue;
            if (level.HasValue)
            {
                var property = (row.item.properties ?? new Property[0]).FirstOrDefault(p => p != null && p.name == "Level");
                if (property == null || property.values == null || property.values.Length == 0 ||
                    property.values[0] == null || property.values[0].Length == 0) continue;
                string value = Convert.ToString(property.values[0][0], CultureInfo.InvariantCulture);
                if (!Regex.IsMatch(value ?? "", @"^\s*" + level.Value + @"(?:\s|\(|$)")) continue;
            }
            var price = row.listing.price;
            var unit = prices.ConvertAsk(price.currency, price.amount, ref expires);
            if (!unit.HasValue) { missingRate = true; continue; }
            decimal current;
            string seller = row.listing.account.name;
            if (!sellers.TryGetValue(seller, out current) || unit.Value < current) sellers[seller] = unit.Value;
        }
        var asks = sellers.Values.OrderBy(n => n).ToArray();
        // With three or more sellers, use the median of the cheapest three.
        // A lone ask is displayed as thin evidence and cannot win.
        return new Estimate {
            Unit = asks.Length == 0 ? (decimal?)null : asks[asks.Length >= 3 ? 1 : 0],
            Sellers = asks.Length, Checked = now, Expires = expires,
            Reason = asks.Length != 0 ? null : missingRate ? "No rate" : "No asks"
        };
    }

    internal async Task CheckAsync(ExpeditionPricing prices, ExpeditionResult[] rows,
        Action<string> progress, CancellationToken token, bool allowTrade = true)
    {
        var jobs = rows.Where(r => r.NeedsListings)
            .GroupBy(r => ExpeditionPricing.Key(r.Name)).ToArray();
        if (jobs.Length == 0) return;
        token.ThrowIfCancellationRequested();
        if (!allowTrade)
        {
            foreach (var row in jobs.SelectMany(group => group)) row.Lookup = "Trade off";
            ExpeditionPricing.Rank(rows);
            progress(null);
            return;
        }
        foreach (var job in jobs)
            foreach (var row in job) row.Lookup = "Queued";
        ExpeditionPricing.Rank(rows);
        progress("Checking gems  0/" + jobs.Length);
        await gate.WaitAsync(token);
        try
        {
            int done = 0;
            string stop = null;
            DateTime deadline = DateTime.UtcNow.AddMinutes(3);
            foreach (var group in jobs)
            {
                token.ThrowIfCancellationRequested();
                var first = group.First();
                string key = prices.League + "\n" + group.Key;
                Estimate quote;
                DateTime now = DateTime.UtcNow;
                Estimate previous;
                cache.TryGetValue(key, out previous);
                quote = previous != null && previous.Checked <= now && previous.Expires > now ? previous : null;
                if (quote == null && stop == null)
                {
                    if (now < holdUntil) stop = "Paused";
                    else if (now >= deadline) stop = "Timed out";
                    else
                    {
                        foreach (var row in group) row.Lookup = "Checking";
                        string count = "  " + (done + 1) + "/" + jobs.Length;
                        try
                        {
                            quote = await Query(prices, first, message => progress(message + count), token);
                            token.ThrowIfCancellationRequested();
                            if (cache.Count >= 240) cache.Clear();
                            if (!quote.NoCache && quote.Expires > DateTime.UtcNow) cache[key] = quote;
                            else cache.Remove(key);
                        }
                        catch (Pause e) { stop = e.Message; }
                        catch (InvalidDataException) { stop = "Bad reply"; }
                        catch (IOException) { stop = "Offline"; }
                        catch (WebException) { stop = "Offline"; }
                        if (stop != null)
                        {
                            token.ThrowIfCancellationRequested();
                            holdUntil = DateTime.UtcNow.AddSeconds(30);
                        }
                    }
                }
                foreach (var row in group)
                {
                    if (quote != null) quote.Apply(row);
                    else
                    {
                        // A failed refresh may show the last estimate for
                        // reference, but must never silently renew it.
                        if (previous != null && previous.Unit.HasValue && !row.Total.HasValue)
                        {
                            previous.Apply(row);
                            row.Stale = true;
                        }
                        row.Lookup = stop;
                    }
                }
                done++;
                ExpeditionPricing.Expire(rows, DateTime.UtcNow);
                ExpeditionPricing.Rank(rows);
                progress(done == jobs.Length ? null : "Checked gems  " + done + "/" + jobs.Length);
            }
        }
        finally { gate.Release(); }
    }

    private async Task<Estimate> Query(ExpeditionPricing prices, ExpeditionResult row,
        Action<string> progress, CancellationToken token)
    {
        string term = RuneshapeCatalog.LevelSuffix.Replace(row.Name, "");
        var response = await Request("search/poe2/" + Uri.EscapeDataString(prices.League),
            SearchBody(term, row.GemLevel, true), progress, token);
        var search = Decode<Search>(response.Json);
        if (search.result == null || String.IsNullOrWhiteSpace(search.id) || search.id.Length > 2048)
            throw new InvalidDataException();
        DateTime now = DateTime.UtcNow;
        DateTime expiry = Expiry(response, now);
        if (search.result.Length == 0)
            return new Estimate { Checked = now, Expires = Min(expiry, now.AddMinutes(1)), Reason = "No asks",
                NoCache = NoCache(response) };
        var ids = search.result.Take(10).ToArray();
        if (ids.Any(id => id == null || !Regex.IsMatch(id, @"\A[a-zA-Z0-9_-]{1,128}\z")))
            throw new InvalidDataException();
        var page = await Request("fetch/" + String.Join(",", ids) + "?query=" +
            Uri.EscapeDataString(search.id) + "&realm=poe2", null, progress, token);
        now = DateTime.UtcNow;
        var estimate = ReadPage(page.Json, prices, term, row.GemLevel, now, Min(expiry, Expiry(page, now)));
        estimate.NoCache = NoCache(response) || NoCache(page);
        if (estimate.Sellers == 0) estimate.Expires = Min(estimate.Expires, now.AddMinutes(1));
        return estimate;
    }

    private static DateTime Min(DateTime a, DateTime b) { return a < b ? a : b; }
    private static bool NoCache(Reply r)
    {
        return Regex.IsMatch(r.Headers["Cache-Control"] ?? "", @"\bno-(store|cache)\b", RegexOptions.IgnoreCase);
    }
    private static DateTime Expiry(Reply response, DateTime now)
    {
        DateTime limit = MarketStamp.Read(response.Headers, now).FreshUntilUtc;
        return Min(limit, now.AddMinutes(5));
    }

    private sealed class Pause : Exception { public Pause(string reason) : base(reason) { } }

    private async Task<Reply> Request(string path, string body, Action<string> progress, CancellationToken token)
    {
        bool search = body != null;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var delay = limits.Wait(search, DateTime.UtcNow);
            if (delay <= TimeSpan.Zero) break;
            if (delay > TimeSpan.FromSeconds(20)) throw new Pause("Rate limit");
            if (delay.TotalSeconds > 1) progress("Waiting " + Math.Ceiling(delay.TotalSeconds) + "s");
            await Task.Delay((int)Math.Ceiling(delay.TotalMilliseconds) + 30, token);
        }
        token.ThrowIfCancellationRequested();
        progress(search ? "Searching" : "Reading asks");
        // The progress callback checks foreground focus and can cancel this scan.
        token.ThrowIfCancellationRequested();
        limits.Start(search, DateTime.UtcNow);
        var reply = await Task.Run(() => send(Trade + path, body, token), token);
        limits.Observe(search, reply.Headers, reply.Status, DateTime.UtcNow);
        token.ThrowIfCancellationRequested();
        if (reply.Status == 429) throw new Pause("Rate limit");
        if (reply.Status == 401 || reply.Status == 403) throw new Pause("No access");
        if (reply.Status != 200) throw new Pause("Trade " + reply.Status);
        return reply;
    }

    private static T Decode<T>(string json) where T : class
    {
        try
        {
            var value = new JavaScriptSerializer { MaxJsonLength = MaxCharacters }.Deserialize<T>(json);
            if (value == null) throw new InvalidDataException();
            return value;
        }
        catch (ArgumentException ex) { throw new InvalidDataException("Invalid price response.", ex); }
        catch (InvalidOperationException ex) { throw new InvalidDataException("Invalid price data.", ex); }
        catch (FormatException ex) { throw new InvalidDataException("Invalid price value.", ex); }
        catch (OverflowException ex) { throw new InvalidDataException("Price outside range.", ex); }
    }

    private static Reply Download(string url, string body, CancellationToken token)
    {
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.UserAgent = AppInfo.UserAgent;
        request.Accept = "application/json";
        request.Timeout = request.ReadWriteTimeout = 12000;
        request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        request.AllowAutoRedirect = false;
        request.ServicePoint.Expect100Continue = false;
        using (token.Register(request.Abort))
        {
            HttpWebResponse response;
            try
            {
                if (body != null)
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(body);
                    request.Method = "POST";
                    request.ContentType = "application/json";
                    request.ContentLength = bytes.Length;
                    using (var stream = request.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);
                }
                response = (HttpWebResponse)request.GetResponse();
            }
            catch (WebException error)
            {
                response = error.Response as HttpWebResponse;
                if (response == null) throw;
            }
            using (response)
            {
                var reply = new Reply { Status = (int)response.StatusCode, Headers = new NameValueCollection(response.Headers) };
                if (reply.Status == 200)
                {
                    using (var input = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    {
                        var buffer = new char[MaxCharacters + 1];
                        int count = input.ReadBlock(buffer, 0, buffer.Length);
                        if (count > MaxCharacters) throw new InvalidDataException();
                        reply.Json = new string(buffer, 0, count);
                    }
                }
                return reply;
            }
        }
    }
}
