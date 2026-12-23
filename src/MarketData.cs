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

// Embedded names and categories used to identify items, independent of prices.
internal static class ItemCatalog
{
    internal static IEnumerable<string[]> Read(string file)
    {
        using (var stream = typeof(ItemCatalog).Assembly.GetManifestResourceStream(file))
        {
            if (stream == null) throw new InvalidDataException("Missing item catalogue " + file);
            using (var reader = new StreamReader(stream))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                    if (line.Length > 0)
                        yield return line.Split('\t');
            }
        }
    }
}

internal sealed class MarketLeague
{
    public string Value { get; set; }
    public string BaseCurrencyText { get; set; }
    public bool IsCurrent { get; set; }

    internal static MarketLeague Pick(IEnumerable<MarketLeague> leagues, string chosenLeague)
    {
        if (!string.IsNullOrEmpty(chosenLeague))
            return leagues.FirstOrDefault(league => league.Value.Equals(chosenLeague, StringComparison.OrdinalIgnoreCase));
        return leagues.FirstOrDefault(league => league.IsCurrent &&
            !league.Value.StartsWith("HC ", StringComparison.OrdinalIgnoreCase) &&
            league.Value.IndexOf("Hardcore", StringComparison.OrdinalIgnoreCase) < 0 &&
            league.Value.IndexOf("SSF", StringComparison.OrdinalIgnoreCase) < 0);
    }
}

internal sealed class MarketItem
{
    public string Name { get; set; }
    public string Type { get; set; }
    public string Text { get; set; }
    public double CurrentPrice { get; set; }
}

internal sealed class MarketEstimate
{
    public MarketItem Item { get; set; }
    public string Message { get; set; }
}

// The time we last checked the feed is distinct from the age reported by its server.
internal sealed class MarketStamp
{
    internal readonly DateTime CheckedUtc, SnapshotUtc, FreshUntilUtc;
    private readonly DateTime? modifiedUtc;

    private MarketStamp(DateTime check, DateTime snapshot, DateTime expiry, DateTime? modified)
    {
        CheckedUtc = check;
        SnapshotUtc = snapshot;
        FreshUntilUtc = expiry;
        modifiedUtc = modified;
    }

    internal bool FreshAt(DateTime now)
    {
        return now >= CheckedUtc && now < FreshUntilUtc;
    }

    internal MarketStamp FailedRefresh()
    {
        return new MarketStamp(CheckedUtc, SnapshotUtc, DateTime.MinValue, modifiedUtc);
    }

    private static DateTime? HttpDate(string value)
    {
        DateTime date;
        if (DateTime.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out date))
            return date;
        return null;
    }

    internal static MarketStamp Read(NameValueCollection headers, DateTime now, MarketStamp revalidated = null)
    {
        DateTime? date = HttpDate(headers["Date"]);
        DateTime? modified = HttpDate(headers["Last-Modified"]) ??
            (revalidated == null ? null : revalidated.modifiedUtc);
        long age;
        bool hasAge = Int64.TryParse(headers["Age"], out age) && age >= 0;
        // An unchanged response cannot reset the age of the same published snapshot.
        DateTime response = now;
        if (date.HasValue && date.Value < response)
            response = date.Value;
        if (hasAge && age > (now - response).TotalSeconds)
            response = age > 315360000 ? DateTime.MinValue : now.AddSeconds(-age);
        DateTime snapshot = modified.HasValue && modified.Value < response ? modified.Value : response;
        if (revalidated != null && revalidated.SnapshotUtc < snapshot)
            snapshot = revalidated.SnapshotUtc;
        DateTime expiry = snapshot.AddMinutes(10);
        string control = headers["Cache-Control"] ?? "";
        var limit = Regex.Match(control, @"(?:^|,)\s*max-age\s*=\s*""?(\d+)", RegexOptions.IgnoreCase);
        int maxAge;
        if (limit.Success && Int32.TryParse(limit.Groups[1].Value, out maxAge))
        {
            DateTime serverExpiry = response.AddSeconds(Math.Min(600, maxAge));
            if (serverExpiry < expiry)
                expiry = serverExpiry;
        }
        else
        {
            DateTime? expires = HttpDate(headers["Expires"]);
            if (expires.HasValue && expires.Value < expiry)
                expiry = expires.Value;
        }
        if ((!date.HasValue && !modified.HasValue && !hasAge) ||
            date > now.AddMinutes(1) || modified > now.AddMinutes(1) ||
            Regex.IsMatch(headers["Warning"] ?? "", @"(?:^|,)\s*11[01]\b") ||
            Regex.IsMatch(headers["CF-Cache-Status"] ?? "", @"^(STALE|UPDATING)$", RegexOptions.IgnoreCase))
            expiry = DateTime.MinValue;
        return new MarketStamp(now, snapshot, expiry, modified);
    }
}

internal sealed class MarketSnapshot<T>
{
    internal readonly T Data;
    internal readonly MarketStamp Stamp;
    internal readonly decimal? ExaltedPerDivine;

    internal MarketSnapshot(T data, MarketStamp stamp, decimal? exaltedPerDivine = null)
    {
        Data = data;
        Stamp = stamp;
        ExaltedPerDivine = exaltedPerDivine;
    }
}

internal sealed class ScoutMarket
{
    private const string Api = "https://api.poe2scout.com/poe2/Leagues";
    private const int MaxCharacters = 4000000;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
    private readonly object cacheLock = new object();
    private readonly Dictionary<string, CacheEntry> cache = new Dictionary<string, CacheEntry>();

    static ScoutMarket()
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
    }

    public Task<MarketLeague[]> GetLeagues(CancellationToken token = default(CancellationToken))
    {
        return Task.Run(delegate
        {
            return Get<MarketLeague[]>(Api, token).Data.Where(x => x != null && !string.IsNullOrWhiteSpace(x.Value)).ToArray();
        }, token);
    }

    public Task<MarketSnapshot<MarketItem[]>> ItemsAsync(string league, bool expedition = false,
        CancellationToken token = default(CancellationToken))
    {
        return Task.Run(delegate
        {
            string marketUrl = Api + "/" + Uri.EscapeDataString(league) + "/Items";
            try { return Get<MarketItem[]>(marketUrl, token, expedition); }
            catch (IOException)
            {
                token.ThrowIfCancellationRequested();
                if (expedition)
                {
                    lock (cacheLock)
                    {
                        CacheEntry last;
                        if (cache.TryGetValue(marketUrl, out last))
                        {
                            DebugLog.Write("Market", "Scout refresh failed. Using stale cached prices.");
                            return new MarketSnapshot<MarketItem[]>((MarketItem[])last.Data, last.Stamp.FailedRefresh());
                        }
                    }
                }
                throw;
            }
        }, token);
    }

    public async Task<MarketEstimate> Estimate(MarketLeague league, Poe2ClipboardItem item, CancellationToken token)
    {
        return Match((await ItemsAsync(league.Value, false, token).ConfigureAwait(false)).Data, item);
    }

    internal static MarketEstimate Match(IEnumerable<MarketItem> marketItems, Poe2ClipboardItem item)
    {
        MarketItem[] matches = marketItems.Where(row => row != null && IsMatch(row, item))
            .Where(row => row.CurrentPrice > 0 && !double.IsInfinity(row.CurrentPrice))
            .Take(2).ToArray();
        if (matches.Length == 1)
            return new MarketEstimate { Item = matches[0] };
        return new MarketEstimate
        {
            Message = matches.Length > 1
                ? "Several variants match. Compare the exact rolls on trade."
                : "POE2 Scout has no price for this exact item. Check trade listings."
        };
    }

    private static bool IsMatch(MarketItem row, Poe2ClipboardItem item)
    {
        if (item.IsUnique)
        {
            return Same(row.Name, item.Name) && Same(row.Type, item.BaseType);
        }
        if (!string.IsNullOrWhiteSpace(row.Name) || !string.IsNullOrWhiteSpace(row.Type))
            return false;

        if (item.IsUncutGem)
        {
            // An uncut gem's level is part of its market identity.
            if (!item.GemLevel.HasValue)
                return false;
            string level = item.GemLevel.Value.ToString(CultureInfo.InvariantCulture);
            return Same(row.Text, item.BaseType + " (Level " + level + ")")
                || Same(row.Text, item.BaseType + " Level " + level);
        }
        return Same(row.Text, item.BaseType);
    }

    private static bool Same(string a, string b)
    {
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    private MarketSnapshot<T> Get<T>(string url, CancellationToken token, bool expedition = false) where T : class
    {
        // Abort may surface as a transport error, including during a stream read.
        // A deliberate cancellation must not become a failed or stale quote.
        string source = url == Api ? "Scout leagues" : "Scout items";
        try { return ReadSnapshot<T>(url, token, expedition, source); }
        catch (IOException ex)
        {
            token.ThrowIfCancellationRequested();
            DebugLog.Error("Market", source + " response could not be read.", ex);
            throw;
        }
        catch (ObjectDisposedException) { token.ThrowIfCancellationRequested(); throw; }
        catch (WebException ex)
        {
            using (var response = ex.Response as HttpWebResponse)
            {
                token.ThrowIfCancellationRequested();
                DebugLog.Error("Market", source +
                    (response == null ? " request failed. " + ex.Status : " HTTP " + (int)response.StatusCode), ex);
            }
            throw new IOException("POE2 Scout could not complete the download.", ex);
        }
    }

    private MarketSnapshot<T> ReadSnapshot<T>(string url, CancellationToken token, bool expedition, string source) where T : class
    {
        lock (cacheLock)
        {
            token.ThrowIfCancellationRequested();
            CacheEntry previous;
            DateTime now = DateTime.UtcNow;
            if (cache.TryGetValue(url, out previous) && previous.Expires > now &&
                (!expedition || previous.Stamp.FreshAt(now)))
                return new MarketSnapshot<T>((T)previous.Data, previous.Stamp);

            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = AppInfo.UserAgent;
            request.Accept = "application/json";
            request.Timeout = 6500;
            request.ReadWriteTimeout = 6500;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            request.AllowAutoRedirect = false;
            if (previous != null && !string.IsNullOrEmpty(previous.ETag))
                request.Headers[HttpRequestHeader.IfNoneMatch] = previous.ETag;

            using (token.Register(request.Abort))
            using (HttpWebResponse response = GetResponse(request))
            {
                DebugLog.Write("Market", source + " HTTP " + (int)response.StatusCode);
                now = DateTime.UtcNow;
                bool unchanged = response.StatusCode == HttpStatusCode.NotModified && previous != null;
                string etag = response.Headers[HttpResponseHeader.ETag];
                bool sameVersion = unchanged || (previous != null && !String.IsNullOrEmpty(etag) && previous.ETag == etag);
                var stamp = MarketStamp.Read(response.Headers, now, sameVersion ? previous.Stamp : null);
                string cacheControl = response.Headers[HttpResponseHeader.CacheControl] ?? "";
                bool store = cacheControl.IndexOf("no-store", StringComparison.OrdinalIgnoreCase) < 0;
                if (!store)
                    cache.Remove(url);
                DateTime localExpiry = cacheControl.IndexOf("no-cache", StringComparison.OrdinalIgnoreCase) >= 0
                    ? now : now.Add(CacheDuration);
                if (unchanged)
                {
                    previous.Expires = localExpiry;
                    previous.Stamp = stamp;
                    return new MarketSnapshot<T>((T)previous.Data, stamp);
                }
                if (response.StatusCode != HttpStatusCode.OK)
                    throw new IOException("POE2 Scout returned an unexpected response.");
                string json = ReadJson(response);
                token.ThrowIfCancellationRequested();
                var serializer = new JavaScriptSerializer { MaxJsonLength = MaxCharacters };
                T parsed;
                try { parsed = serializer.Deserialize<T>(json); }
                catch (ArgumentException ex) { throw new IOException("POE2 Scout returned an unreadable response.", ex); }
                catch (InvalidOperationException ex) { throw new IOException("POE2 Scout returned an unreadable response.", ex); }
                if (parsed == null)
                    throw new IOException("POE2 Scout returned an empty response.");
                token.ThrowIfCancellationRequested();

                if (store)
                {
                    if (cache.Count >= 12)
                        cache.Clear();
                    cache[url] = new CacheEntry
                    {
                        Data = parsed,
                        ETag = etag,
                        Stamp = stamp,
                        Expires = localExpiry
                    };
                }
                return new MarketSnapshot<T>(parsed, stamp);
            }
        }
    }

    private static HttpWebResponse GetResponse(HttpWebRequest request)
    {
        try { return (HttpWebResponse)request.GetResponse(); }
        catch (WebException ex)
        {
            var response = ex.Response as HttpWebResponse;
            if (response != null && response.StatusCode == HttpStatusCode.NotModified)
                return response;
            throw; // Get logs the request failure and disposes the response.
        }
    }

    private static string ReadJson(HttpWebResponse response)
    {
        using (Stream stream = response.GetResponseStream())
        using (var reader = new StreamReader(stream, Encoding.UTF8))
        {
            var data = new StringBuilder();
            var buffer = new char[8192];
            int read;
            while ((read = reader.Read(buffer, 0, buffer.Length)) != 0)
            {
                if (data.Length + read > MaxCharacters)
                    throw new IOException("The POE2 Scout snapshot exceeds the download limit.");
                data.Append(buffer, 0, read);
            }
            return data.ToString();
        }
    }

    private sealed class CacheEntry
    {
        public object Data;
        public MarketStamp Stamp;
        public string ETag;
        public DateTime Expires;
    }
}
