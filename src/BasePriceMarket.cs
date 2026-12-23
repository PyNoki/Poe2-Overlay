using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed class BasePriceQuote
{
    public decimal? Price { get; set; }
    public decimal? LowPrice { get; set; }
    public string Currency { get; set; }
    public string Source { get; set; }
    public string SourceUrl { get; set; }
    public string Detail { get; set; }
    public bool IsError { get; set; }
    public int? SampleCount { get; set; }
    public DateTime? SnapshotUtc { get; set; }
    public DateTime RetrievedUtc { get; set; }
}

internal sealed partial class BasePriceMarket
{
    private const string Page = "https://www.poe2way.com/market/bases";
    private const string ScriptPrefix = "<script>self.__next_f.push(";
    private const string ScriptSuffix = ")</script>";
    private const int MaxCharacters = 8000000;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
    private static readonly string[] LevelBands = { "<75", "75-79", "80", "81", "82", "83+" };
    private readonly object cacheLock = new object();
    private readonly Dictionary<string, Snapshot> cache = new Dictionary<string, Snapshot>(StringComparer.OrdinalIgnoreCase);

    static BasePriceMarket()
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
    }

    public Task<BasePriceQuote> Estimate(string league, string baseName, CancellationToken cancellationToken = default(CancellationToken))
    {
        string url = LeaguePage(league);
        return Task.Run(() => Quote(GetSnapshot(league, url, cancellationToken), url, baseName), cancellationToken);
    }

    public Task<string[]> GetChoicesAsync(string league, CancellationToken cancellationToken)
    {
        string url = LeaguePage(league);
        return Task.Run(delegate
        {
            Snapshot snapshot = GetSnapshot(league, url, cancellationToken);
            if (snapshot.Failure != null)
                return new string[0];
            return NormalRows(snapshot).Select(row => Field(row, "nameEn") as string)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .GroupBy(name => name, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() == 1)
                .Select(group => group.Key)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }, cancellationToken);
    }

    internal static BasePriceQuote ReadQuote(string html, string league, string baseName)
    {
        return Quote(ParseSnapshot(html, league), LeaguePage(league), baseName);
    }

    private Snapshot GetSnapshot(string league, string url, CancellationToken cancellationToken)
    {
        lock (cacheLock)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Snapshot snapshot;
            if (cache.TryGetValue(league, out snapshot) && snapshot.Expires > DateTime.UtcNow)
                return snapshot;
            try
            {
                snapshot = ParseSnapshot(ReadPage(url, cancellationToken), league);
            }
            catch (IOException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                snapshot = new Snapshot { Failure = "The POE2WAY base-item snapshot is unavailable.", IsError = true };
            }
            snapshot.RetrievedUtc = DateTime.UtcNow;
            snapshot.Expires = snapshot.RetrievedUtc.Add(CacheDuration);
            if (cache.Count >= 4)
                cache.Clear();
            cache[league] = snapshot;
            return snapshot;
        }
    }

    private static string LeaguePage(string league, string page = Page)
    {
        if (string.IsNullOrWhiteSpace(league))
            throw new ArgumentException("Choose a trade league.", "league");
        return page + "?league=" + Uri.EscapeDataString(league);
    }

    private static IEnumerable<Dictionary<string, object>> NormalRows(Snapshot snapshot)
    {
        return snapshot.Items.OfType<Dictionary<string, object>>()
            .Where(row => Same(Field(row, "baseKind") as string, "normal"));
    }

    private static BasePriceQuote Quote(Snapshot snapshot, string url, string baseName)
    {
        var result = new BasePriceQuote
        {
            Currency = "Exalted Orb",
            Source = "POE2WAY",
            SourceUrl = url,
            RetrievedUtc = snapshot.RetrievedUtc,
            IsError = snapshot.IsError,
            Detail = snapshot.Failure ?? "POE2WAY has no priced Normal listings for this exact base."
        };
        if (snapshot.Failure != null)
            return result;

        Dictionary<string, object>[] exactRows = NormalRows(snapshot)
            .Where(row => Same(Field(row, "nameEn") as string, baseName))
            .Take(2).ToArray();
        if (exactRows.Length != 1)
            return result;

        var rowMatch = exactRows[0];
        var bands = Field(rowMatch, "bands") as Dictionary<string, object>;
        DateTime snapshotDay;
        if (bands == null || !TryDate(Field(rowMatch, "latestDay"), out snapshotDay)
            || snapshotDay > snapshot.AsOfDay || snapshotDay < snapshot.AsOfDay.AddDays(1 - snapshot.WindowDays))
            return result;

        // Prefer the lowest observed item-level band for an ordinary base.
        Band chosen = null;
        foreach (string level in LevelBands)
        {
            var values = Field(bands, level) as Dictionary<string, object>;
            decimal median;
            int count;
            if (values == null || !TryAmount(Field(values, "medianEx"), out median)
                || !TryCount(Field(values, "listings"), out count))
                continue;
            decimal lower;
            var band = new Band
            {
                Level = level,
                Count = count,
                Median = median,
                Low = TryAmount(Field(values, "p10Ex"), out lower) && lower <= median ? lower : (decimal?)null
            };
            if (chosen == null)
                chosen = band;
            if (count >= 5)
            {
                chosen = band;
                break;
            }
        }
        if (chosen == null)
            return result;

        result.Price = chosen.Median;
        result.LowPrice = chosen.Low;
        result.SampleCount = chosen.Count;
        result.SnapshotUtc = snapshotDay;
        string levelLabel = chosen.Level == "<75" ? "under 75" : chosen.Level;
        result.Detail = string.Format(CultureInfo.CurrentCulture, "Listing median for item level {0} · {1:N0} listings in the {2}-day window.",
            levelLabel, chosen.Count, snapshot.WindowDays);
        return result;
    }

    private static Snapshot ParseSnapshot(string html, string league, string marker = "baseKind")
    {
        var serializer = new JavaScriptSerializer { MaxJsonLength = MaxCharacters };
        int start = 0;
        while ((start = html.IndexOf(ScriptPrefix, start, StringComparison.Ordinal)) >= 0)
        {
            start += ScriptPrefix.Length;
            int end = html.IndexOf(ScriptSuffix, start, StringComparison.Ordinal);
            if (end < 0)
                break;
            string encoded = html.Substring(start, end - start);
            start = end + ScriptSuffix.Length;
            if (encoded.IndexOf(marker, StringComparison.Ordinal) < 0)
                continue;
            try
            {
                var chunk = serializer.DeserializeObject(encoded) as object[];
                string records = chunk != null && chunk.Length == 2 ? chunk[1] as string : null;
                if (records == null)
                    continue;
                foreach (string line in records.Split('\n'))
                {
                    int colon = line.IndexOf(':');
                    if (colon < 1 || line.IndexOf("\"" + marker + "\"", StringComparison.Ordinal) < 0)
                        continue;
                    Snapshot snapshot = FindSnapshot(serializer.DeserializeObject(line.Substring(colon + 1)), league);
                    if (snapshot != null)
                        return snapshot;
                }
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
        }
        throw new IOException(marker == "uniqueKey" ? "The public unique-item table could not be read."
            : "The public Normal base-item table could not be read.");
    }

    private static Snapshot FindSnapshot(object node, string league)
    {
        var props = node as Dictionary<string, object>;
        var children = node as object[];
        if (props != null)
        {
            var items = Field(props, "items") as object[];
            int days;
            DateTime asOf;
            if (items != null && TryDate(Field(props, "asOfDay"), out asOf)
                && TryCount(Field(props, "windowDays"), out days) && days <= 90)
            {
                string pageLeague = Field(props, "league") as string;
                return Same(pageLeague, league)
                    ? new Snapshot { Items = items, AsOfDay = asOf, WindowDays = days }
                    : new Snapshot { Failure = "POE2WAY has no Normal base snapshot for the selected league." };
            }
            children = props.Values.ToArray();
        }
        if (children != null)
        {
            foreach (object child in children)
            {
                Snapshot found = FindSnapshot(child, league);
                if (found != null)
                    return found;
            }
        }
        return null;
    }

    private static string ReadPage(string url, CancellationToken cancellationToken)
    {
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.UserAgent = AppInfo.UserAgent;
        request.Accept = "text/html";
        request.Timeout = 8000;
        request.ReadWriteTimeout = 8000;
        request.AllowAutoRedirect = false;
        request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        try
        {
            using (cancellationToken.Register(request.Abort))
            using (var response = (HttpWebResponse)request.GetResponse())
            {
                if (response.StatusCode != HttpStatusCode.OK)
                    throw new IOException("POE2WAY returned an unexpected response.");
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    var html = new StringBuilder();
                    var buffer = new char[8192];
                    int read;
                    while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (html.Length + read > MaxCharacters)
                            throw new IOException("The POE2WAY page exceeds the download limit.");
                        html.Append(buffer, 0, read);
                    }
                    return html.ToString();
                }
            }
        }
        catch (WebException exception)
        {
            if (exception.Response != null)
                exception.Response.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
            throw new IOException("POE2WAY could not be reached.", exception);
        }
        catch (ObjectDisposedException) { cancellationToken.ThrowIfCancellationRequested(); throw; }
    }

    private static object Field(Dictionary<string, object> fields, string key)
    {
        object value;
        return fields.TryGetValue(key, out value) ? value : null;
    }

    private static bool Same(string actual, string expected)
    {
        return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryDate(object value, out DateTime date)
    {
        return DateTime.TryParseExact(value as string, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out date);
    }

    private static bool TryCount(object value, out int count)
    {
        return int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.None,
            CultureInfo.InvariantCulture, out count) && count > 0;
    }

    private static bool TryAmount(object value, out decimal price)
    {
        return decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float,
            CultureInfo.InvariantCulture, out price) && price > 0;
    }

    private sealed class Snapshot
    {
        public object[] Items;
        public DateTime AsOfDay;
        public DateTime RetrievedUtc, Expires;
        public int WindowDays;
        public string Failure;
        public bool IsError;
    }

    private sealed class Band
    {
        public string Level;
        public int Count;
        public decimal Median;
        public decimal? Low;
    }
}
