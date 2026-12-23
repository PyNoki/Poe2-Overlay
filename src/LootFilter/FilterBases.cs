using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal sealed class FilterBase
{
    public string Name;
    public int MinLevel, MaxLevel;
    public decimal Exalted;
    public int Listings;
    public DateTime AsOfUtc;
}

internal static class FilterBases
{
    internal static Task<FilterBase[]> FetchAsync(string league, CancellationToken token)
    {
        return Task.Run(() => BasePriceMarket.FetchFilterBases(league, false, token), token);
    }

    internal static Task<FilterBase[]> FetchUniquesAsync(string league, CancellationToken token)
    {
        return Task.Run(() => BasePriceMarket.FetchFilterBases(league, true, token), token);
    }
}

internal sealed partial class BasePriceMarket
{
    private static readonly HashSet<string> CraftingClasses = new HashSet<string>(StringComparer.Ordinal)
    {
        "body-armours", "helmets", "boots", "gloves", "shields", "bucklers", "foci",
        "amulets", "belts", "rings", "quivers", "bows", "crossbows", "daggers",
        "traps", "spears", "talismans", "quarterstaves", "staves", "wands", "sceptres",
        "one-hand-maces", "two-hand-maces", "one-hand-swords", "two-hand-swords"
    };

    internal static FilterBase[] FetchFilterBases(string league, bool uniques, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(league))
            return new FilterBase[0];

        // One request per table per refresh. Propagate failed downloads so the
        // caller can retain its last successful filter.
        if (uniques)
        {
            string url = LeaguePage(league, "https://www.poe2way.com/market/uniques");
            string standard = ReadPage(url, token);
            token.ThrowIfCancellationRequested();
            string unidentified = ReadPage(url + "&variant=unidentified", token);
            return ReadFilterUniques(standard, unidentified, league, DateTime.UtcNow, token);
        }
        string html = ReadPage(LeaguePage(league), token);
        return ReadFilterBases(html, league, DateTime.UtcNow, token);
    }

    private static bool CurrentTable(Snapshot snapshot, DateTime nowUtc)
    {
        // POE2WAY publishes UTC calendar days and a rolling listing window.
        // Never stamp a downloaded snapshot with the time of this refresh.
        return snapshot.Failure == null && snapshot.WindowDays <= 14
            && snapshot.AsOfDay <= nowUtc.Date && (nowUtc.Date - snapshot.AsOfDay).Days <= 2;
    }

    private static bool SafeBaseName(string name)
    {
        return !string.IsNullOrWhiteSpace(name) && name == name.Trim()
            && Regex.IsMatch(name, @"\A[A-Za-z][A-Za-z0-9 '’-]{0,94}\z");
    }

    private static bool TryLowListing(Dictionary<string, object> values,
        out decimal price, out int count, out decimal median)
    {
        object low = Field(values, "p10Ex");
        price = median = 0;
        return TryCount(Field(values, "listings"), out count) && count >= 30
            && TryAmount(Field(values, "medianEx"), out median)
            && TryAmount(low, out price) && price <= median;
    }

    internal static FilterBase[] ReadFilterBases(string html, string league, DateTime nowUtc, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Snapshot snapshot = ParseSnapshot(html, league);
        token.ThrowIfCancellationRequested();
        if (!CurrentTable(snapshot, nowUtc))
            return new FilterBase[0];

        var result = new List<FilterBase>();
        foreach (var group in NormalRows(snapshot).GroupBy(r => Field(r, "nameEn") as string, StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            string name = group.Key;
            if (group.Count() != 1 || !SafeBaseName(name))
                continue;

            var row = group.First();
            DateTime day;
            var bands = Field(row, "bands") as Dictionary<string, object>;
            if (bands == null || !CraftingClasses.Contains(Field(row, "cls") as string)
                || (row.ContainsKey("rarity") && !Same(Field(row, "rarity") as string, "normal"))
                || !TryDate(Field(row, "latestDay"), out day) || day != snapshot.AsOfDay)
                continue;

            // A base's latestDay covers the name. Samples and quartiles must
            // independently qualify in each band, including single levels.
            foreach (string level in LevelBands)
            {
                var values = Field(bands, level) as Dictionary<string, object>;
                decimal price, median, lower, upper;
                int count;
                if (values == null || !TryLowListing(values, out price, out count, out median)
                    || !TryAmount(Field(values, "p25Ex"), out lower) || lower < price || lower > median || lower < median / 2
                    || !TryAmount(Field(values, "p75Ex"), out upper) || upper < median || upper / 2 > median)
                    continue;

                int min, max;
                switch (level)
                {
                    case "<75": min = 1; max = 74; break;
                    case "75-79": min = 75; max = 79; break;
                    case "80": min = max = 80; break;
                    case "81": min = max = 81; break;
                    case "82": min = max = 82; break;
                    case "83+": min = 83; max = 0; break;
                    default: continue;
                }
                result.Add(new FilterBase
                {
                    Name = name, MinLevel = min, MaxLevel = max,
                    Exalted = price, Listings = count, AsOfUtc = day
                });
            }
        }
        return result.ToArray();
    }

    internal static FilterBase[] ReadFilterUniques(string standard, string unidentified, string league, DateTime nowUtc, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Snapshot known = ParseSnapshot(standard, league, "uniqueKey");
        token.ThrowIfCancellationRequested();
        Snapshot unknown = ParseSnapshot(unidentified, league, "uniqueKey");
        token.ThrowIfCancellationRequested();
        if (!CurrentTable(known, nowUtc) || !CurrentTable(unknown, nowUtc)
            || known.AsOfDay != unknown.AsOfDay || known.WindowDays != unknown.WindowDays)
            return new FilterBase[0];

        var knownRows = known.Items.OfType<Dictionary<string, object>>().Where(r => Same(Field(r, "variant") as string, "standard"));
        var unknownRows = unknown.Items.OfType<Dictionary<string, object>>().Where(r => Same(Field(r, "variant") as string, "unidentified"));
        if (!knownRows.Any() || !unknownRows.Any())
            return new FilterBase[0];

        var result = new List<FilterBase>();
        foreach (var group in knownRows.Concat(unknownRows).GroupBy(r => Field(r, "baseEn") as string, StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            string name = group.Key;
            // A ground filter sees the base only. Check *all* matching rows for
            // ambiguity before dropping thin or old samples from either table.
            if (!SafeBaseName(name) || name.StartsWith("Runemastered ", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Runeforged ", StringComparison.OrdinalIgnoreCase)
                || group.Select(r => Field(r, "uniqueKey") as string).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 1
                || group.GroupBy(r => Field(r, "variant") as string, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
                continue;

            FilterBase chosen = null;
            bool observedUnidentified = false;
            foreach (var row in group)
            {
                string item = Field(row, "nameEn") as string;
                string baseId = Field(row, "baseId") as string;
                DateTime day;
                decimal price, median;
                int count;
                if (string.IsNullOrWhiteSpace(item) || !Same(Field(row, "uniqueKey") as string, item + "::" + name)
                    || !Same(Field(row, "baseKey") as string, name) || string.IsNullOrWhiteSpace(baseId)
                    || baseId.IndexOf("Verisium", StringComparison.OrdinalIgnoreCase) >= 0
                    || !TryDate(Field(row, "latestDay"), out day) || day != known.AsOfDay
                    || !TryLowListing(row, out price, out count, out median))
                    continue;
                if (Same(Field(row,"variant") as string,"unidentified")) observedUnidentified = true;
                if (chosen == null || price < chosen.Exalted)
                    chosen = new FilterBase { Name = name, MinLevel = 1, Exalted = price, Listings = count, AsOfUtc = day };
            }
            if (chosen != null && observedUnidentified)
                result.Add(chosen);
        }
        return result.ToArray();
    }
}
