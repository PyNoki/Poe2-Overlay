using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// Filter generation uses whole-league snapshots, never one request per item.
// The normal-base and unique distributions describe listing history. Their
// dates are kept separate from the much shorter currency quote lifetime.
internal sealed class FilterMarket
{
    internal MarketSnapshot<MarketItem[]> Scout;
    internal FilterBase[] Bases = new FilterBase[0], Uniques = new FilterBase[0];
    internal string League;
    internal DateTime CheckedUtc;
    internal decimal Chaos, Divine;
    internal bool Fresh { get { return Scout != null && Scout.Stamp.FreshAt(DateTime.UtcNow); } }

    internal static async Task<FilterMarket> Fetch(string league, ScoutMarket scout, CancellationToken token)
    {
        if (String.IsNullOrWhiteSpace(league)) throw new IOException("Choose a league in Price check.");
        var data = new FilterMarket { League = league };
        data.Scout = await scout.ItemsAsync(league, true).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        data.CheckedUtc = DateTime.UtcNow;
        if (!data.Fresh) return data;
        try { data.Bases = await FilterBases.FetchAsync(league,token).ConfigureAwait(false); }
        catch (IOException) { }
        token.ThrowIfCancellationRequested();
        try { data.Uniques = await FilterBases.FetchUniquesAsync(league,token).ConfigureAwait(false); }
        catch (IOException) { }
        token.ThrowIfCancellationRequested();
        return data;
    }
}

internal sealed class FilterState
{
    public FilterOptions Options = new FilterOptions();
    public JackpotOptions Jackpot = new JackpotOptions();
    public string League = "";
    public decimal LastFloor = 0;
    public string LastUnit = "ex";
    public Dictionary<string,long> BelowSince = new Dictionary<string,long>();
    public Dictionary<string,string> Signals = new Dictionary<string,string>();
    public string OutputHash = "";
    public long LastSuccess = 0;
}

internal sealed class FilterRun
{
    internal string Text, Summary;
    internal List<FilterEntry> UniqueEntries = new List<FilterEntry>();
    internal FilterEntry[] Entries;
    internal Dictionary<string,long> BelowSince = new Dictionary<string,long>();
    internal Dictionary<string,string> Signals = new Dictionary<string,string>();
    internal int Priced, Missing, Promotions, JackpotCount, Changed, BaseCount, UniqueCount;
    internal bool Partial;
}

internal static class FilterEngine
{
    internal const string Banner = "# Poe2 Overlay managed PoE2 loot filter";
    internal const string Boundary = "# End of Poe2 Overlay rules";
    private const string Visible = "SetFontSize 37\nSetTextColor 246 240 215 255\nSetBackgroundColor 15 18 23 230";
    private const string Highlight = "SetFontSize 42\nSetTextColor 96 247 255 255\nSetBorderColor 96 247 255 255\nSetBackgroundColor 8 36 46 245\nMinimapIcon 1 Cyan Diamond\nPlayEffect Cyan Temp";
    private const string High = "SetFontSize 45\nSetTextColor 255 235 155 255\nSetBorderColor 255 203 70 255\nSetBackgroundColor 63 28 6 250\nPlayEffect Yellow\nMinimapIcon 0 Yellow Star\nPlayAlertSound 2 180";
    private const string Potential = "SetFontSize 45\nSetTextColor 255 238 250 255\nSetBorderColor 246 130 251 255\nSetBackgroundColor 66 15 83 246\nPlayEffect Purple\nMinimapIcon 0 Purple Star\nPlayAlertSound 3 200";

    private static void Rule(StringBuilder text, string conditions, string style)
    {
        text.AppendLine(style == null ? "Hide" : "Show");
        foreach (string line in conditions.Split('\n')) text.Append("    ").AppendLine(line);
        if (style != null)
            foreach (string line in style.Split('\n')) text.Append("    ").AppendLine(line);
        text.AppendLine();
    }

    private static string Level(FilterBase quote)
    {
        return quote.MaxLevel == 0 ? quote.MinLevel+"+" : quote.MinLevel == quote.MaxLevel ?
            quote.MinLevel.ToString() : quote.MinLevel+"–"+quote.MaxLevel;
    }

    private static string LevelCondition(FilterBase quote)
    {
        return "\nItemLevel >= "+quote.MinLevel+(quote.MaxLevel > 0 ? "\nItemLevel <= "+quote.MaxLevel : "");
    }

    private static int Count(decimal threshold, decimal unit, bool stack)
    {
        if (threshold <= unit) return 1;
        // Don't produce impossible huge integer literals for near-zero quotes.
        if (!stack || unit < threshold/5000m) return 0;
        return (int)Math.Ceiling(threshold/unit);
    }

    private static string Stack(int count) { return count > 1 ? "\nStackSize >= "+count : ""; }

    private static string Commodity(FilterEntry e, FilterState state, FilterMarket data, FilterRun run, StringBuilder rules)
    {
        var options = state.Options;
        if (!e.Price.HasValue || e.Price.Value <= 0)
        {
            run.Missing++;
            e.Status = "No quote · show";
            Rule(rules,e.Conditions,Visible);
            return "unknown";
        }
        run.Priced++;
        decimal price = e.Price.Value;
        decimal unit = options.Currency=="chaos" ? data.Chaos : options.Currency=="div" ? data.Divine : 1m;
        int top = Count(options.Highlight*unit*5,price,e.Stackable);
        int high = Count(options.Highlight*unit,price,e.Stackable);
        if (top != 0) Rule(rules,e.Conditions+Stack(top),High);
        if (high != 0 && high != top) Rule(rules,e.Conditions+Stack(high),Highlight);
        if (high==1) run.Promotions++;
        e.Status = top == 1 ? "Gold" : high == 1 ? "Highlight" : high > 1 ? "Highlight ×"+high : "Source rules";
        string result = top + "/" + high;
        if (price >= options.HideBelow*unit)
        {
            if (options.HideBelow>0 && high!=1)
            {
                Rule(rules,e.Conditions,Visible);
                if (high==0) e.Status="Above floor · show";
                result+="/visible";
            }
            return result;
        }

        // Newly low items remain visible until a later independent sample.
        // Pressing Apply repeatedly on a cached quote can never unlock hiding.
        long since;
        long observed = data.Scout.Stamp.SnapshotUtc.Ticks;
        if (!String.Equals(state.League,data.League,StringComparison.OrdinalIgnoreCase) ||
            state.LastFloor != options.HideBelow || state.LastUnit!=options.Currency || !state.BelowSince.TryGetValue(e.Key,out since) ||
            since <= 0 || observed < since) since = observed;
        run.BelowSince[e.Key] = since;
        if (observed - since < TimeSpan.FromMinutes(30).Ticks)
        {
            Rule(rules,e.Conditions,Visible);
            e.Status = "Low once · show";
            return result+"/hold";
        }
        int keep = Count(options.HideBelow*unit,price,e.Stackable);
        if (keep == 0 && e.Stackable)
        {
            // An extremely cheap unit can still have valuable oversized stacks.
            // Stay conservative if the required stack cannot be expressed.
            Rule(rules,e.Conditions,Visible);
            e.Status = "Show · check stack";
            return result+"/large";
        }
        if (keep > 1 && keep != high) Rule(rules,e.Conditions+Stack(keep),Visible);
        Rule(rules,e.Conditions,null);
        e.Status = keep > 1 ? "Hide below ×"+keep : "Low · hide";
        return result+"/hide"+keep;
    }

    internal static FilterRun Generate(FilterState state, FilterMarket data, string original)
    {
        if (!data.Fresh) throw new IOException("STALE market data. Previous filter kept.");
        FilterOptions options = state.Options;
        if (options.Highlight < .01m || options.Highlight > 100000 || options.HideBelow < 0 ||
            options.HideBelow > options.Highlight || !new[]{"chaos","ex","div"}.Contains(options.Currency))
            throw new IOException("Check the filter thresholds.");
        var names = data.Scout.Data.Where(i=>i!=null && String.IsNullOrEmpty(i.Type) && String.IsNullOrEmpty(i.Name))
            .Select(i=>i.Text).Where(n=>!String.IsNullOrWhiteSpace(n));
        var run = new FilterRun { Entries = FilterCatalog.Build(original,names) };
        var query = run.Entries.Where(e=>!e.Gear).Select(e=>e.Name).Concat(new[]{"Chaos Orb","Divine Orb"})
            .Distinct(StringComparer.OrdinalIgnoreCase).Select(name=>new ExpeditionRow(System.Drawing.Rectangle.Empty,
                name,new RitualItem{Name=name,Quantity=1})).ToArray();
        var pricing = new ExpeditionPricing(data.League,query);
        pricing.AddScout(data.Scout.Data,data.Scout.Stamp);
        var quotes = pricing.Evaluate().Where(r=>r.Total>0 && !r.Stale)
            .ToDictionary(r=>r.Row.Ritual.Name,r=>r.Total.Value,StringComparer.OrdinalIgnoreCase);
        decimal chaos, divine;
        if (!quotes.TryGetValue("Chaos Orb",out chaos) || !quotes.TryGetValue("Divine Orb",out divine) ||
            quotes.Count < query.Length/3)
            throw new IOException("Incomplete market data. Previous filter kept.");
        data.Chaos=chaos; data.Divine=divine;
        decimal highlightEx=options.Highlight*(options.Currency=="div"?divine:options.Currency=="chaos"?chaos:1m);
        decimal minEx = state.Jackpot.Minimum*(state.Jackpot.Unit=="div" ? divine :
            state.Jackpot.Unit=="chaos" ? chaos : 1m);
        var bases = data.Bases.ToLookup(b=>b.Name,StringComparer.OrdinalIgnoreCase);
        var uniques = data.Uniques.ToLookup(b=>b.Name,StringComparer.OrdinalIgnoreCase);
        var manual = new StringBuilder();
        var rules = new StringBuilder();
        foreach (var e in run.Entries)
        {
            decimal amount;
            if (!e.Gear && quotes.TryGetValue(e.Name,out amount)) e.Price = amount;
            if (e.Gear && bases.Contains(e.Name)) e.Price = bases[e.Name].Max(b=>b.Exalted);
            string choice;
            if (options.Rules.TryGetValue(e.Key,out choice) && (choice=="Show" || choice=="Hide"))
            {
                Rule(manual,e.Conditions,choice=="Show" ? Visible : null);
                run.Signals[e.Key]=choice;
                e.Status="Always "+choice.ToLowerInvariant();
            }
            else if (!e.Gear)
                run.Signals[e.Key]=Commodity(e,state,data,run,rules);
            else
            {
                var tags = new List<string>();
                e.Status = "Source rules";
                // Normal listing prices apply only to normal, uncorrupted items
                // in this exact item-level band. Never transfer them to rares.
                foreach (var band in bases[e.Name].OrderByDescending(b=>b.Exalted).ThenBy(b=>b.MinLevel))
                {
                    run.BaseCount++;
                    if (e.Status=="Source rules") e.Status="Normal "+Level(band)+" · P10";
                    bool jackpot = state.Jackpot.Bases && band.Exalted >= minEx;
                    if (!jackpot && band.Exalted < highlightEx) continue;
                    var target = "BaseType == \""+e.Name+"\"\nRarity Normal\nCorrupted False"+LevelCondition(band);
                    Rule(rules,target,jackpot ? Potential : Highlight);
                    if (jackpot) { run.JackpotCount++; if(tags.Count==0) e.Status="Potential "+Level(band); }
                    else if(tags.Count==0) e.Status="Highlight "+Level(band);
                    tags.Add((jackpot?"P":"B")+Level(band));
                }
                run.Signals[e.Key]=String.Join(",",tags);
            }
            if (e.Gear && uniques[e.Name].Count()==1)
            {
                var u=uniques[e.Name].First();
                run.UniqueCount++;
                // A separate entry makes it possible to control the unique
                // without changing the non-unique base's manual override.
                string key="Unique:"+e.Name;
                var target="BaseType == \""+e.Name+"\"\nRarity Unique";
                bool jackpot=state.Jackpot.Uniques && u.Exalted>=minEx;
                string status="Unique · P10";
                if (options.Rules.TryGetValue(key,out choice) && (choice=="Hide" || choice=="Show"))
                {
                    Rule(manual,target,choice=="Hide"?null:Visible);
                    status="Always "+choice.ToLowerInvariant();
                    run.Signals[key]=choice;
                }
                else if (jackpot)
                {
                    Rule(rules,target+"\nIdentified False\nCorrupted False",Potential);
                    status="Potential · P10";
                    run.JackpotCount++;
                    run.Signals[key]="Potential";
                }
                run.UniqueEntries.Add(new FilterEntry {Key=key,Name=e.Name,Category="Unique bases",Status=status,Price=u.Exalted,Conditions=target});
            }
        }
        run.Entries=run.Entries.Concat(run.UniqueEntries).ToArray();
        if (!data.Fresh) throw new IOException("Prices expired during refresh. Previous filter kept.");
        if (state.Jackpot.Inspect)
        {
            const string eligible="\nRarity Rare\nIdentified False\nUnidentifiedItemTier >= 4\nItemLevel >= ";
            const string style="SetFontSize 42\nSetTextColor 210 230 255 255\nSetBorderColor 97 168 255 255\nSetBackgroundColor 22 37 68 240\nMinimapIcon 1 Blue Diamond\nPlayEffect Blue";
            Rule(rules,"Class == \"Boots\""+eligible+"82",style);
            Rule(rules,"Class == \"Gloves\""+eligible+"60",style);
        }
        var text=new StringBuilder();
        text.AppendLine(Banner).AppendLine("# Edit in Poe2 Overlay. Changes to this file pause automatic replacement.")
            .AppendLine("# Manual decisions").Append(manual)
            .AppendLine("# Price rules").Append(rules).AppendLine(Boundary);
        if (String.IsNullOrWhiteSpace(original)) text.AppendLine("Show");
        else text.Append(original.TrimEnd()).AppendLine();
        run.Text=text.ToString();
        run.Changed=run.Signals.Keys.Union(state.Signals.Keys).Count(k=>{
            string a,b;
            run.Signals.TryGetValue(k,out a); state.Signals.TryGetValue(k,out b);
            return a!=b;
        });
        run.Partial = data.Bases.Length == 0 || data.Uniques.Length == 0;
        var dates = data.Bases.Concat(data.Uniques).Select(b=>b.AsOfUtc).ToArray();
        run.Summary=run.Priced+" priced · "+run.Missing+" unquoted · "+run.JackpotCount+" potential  |  "+
            (dates.Length==0 ? "No gear data" : "Gear P10 "+dates.Min().ToString("d MMM",CultureInfo.InvariantCulture));
        if (run.Partial && dates.Length>0) run.Summary += " (partial)";
        return run;
    }
}
