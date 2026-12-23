using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed class FilterStore
{
    internal const string FileName = "Poe2 Overlay.filter";
    internal readonly string Root, StatePath, Output;
    private static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);

    internal FilterStore(string root, string statePath)
    {
        Root=root; StatePath=statePath; Output=Path.Combine(root,FileName);
    }

    internal static FilterStore Local()
    {
        return new FilterStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "My Games","Path of Exile 2"),Path.Combine(AppInfo.DataDirectory,"filter.json"));
    }

    private static bool Regular(string path)
    {
        var info = new FileInfo(path);
        return info.Exists && (info.Attributes & FileAttributes.ReparsePoint)==0 && info.Length<8000000;
    }

    internal FilterSource[] Sources()
    {
        var sources=new List<FilterSource>();
        string active="";
        string config=Path.Combine(Root,"poe2_production_Config.ini");
        if (Regular(config))
        {
            string line=File.ReadLines(config).FirstOrDefault(s=>s.StartsWith("item_filter=",StringComparison.Ordinal));
            if(line!=null) active=line.Substring("item_filter=".Length).Trim();
        }
        if (Directory.Exists(Root))
        {
            foreach (string file in Directory.GetFiles(Root,"*.filter"))
            {
                if (!Regular(file) || String.Equals(Output,file,StringComparison.OrdinalIgnoreCase)) continue;
                string name=Path.GetFileNameWithoutExtension(file);
                sources.Add(new FilterSource {Id="local:"+name,Name=name+" (local)",Path=file});
            }
            string online=Path.Combine(Root,"OnlineFilters");
            if (Directory.Exists(online))
                foreach (string file in Directory.GetFiles(online))
                {
                    if(!Regular(file)) continue;
                    string[] header=File.ReadLines(file).Take(12).ToArray();
                    string label=header.FirstOrDefault(s=>s.StartsWith("#name:",StringComparison.Ordinal));
                    if (label==null || !header.Contains("#realm:poe2") || header.Any(l=>l.StartsWith("#errors:") && l.Length>8)) continue;
                    sources.Add(new FilterSource {Id="online:"+Path.GetFileName(file),Name=label.Substring(6)+" (online)",Path=file});
                }
        }
        var selected=sources.FirstOrDefault(s=>String.Equals(Path.GetFileName(s.Path),active,StringComparison.OrdinalIgnoreCase)
            || String.Equals(Path.GetFileNameWithoutExtension(s.Path),active,StringComparison.OrdinalIgnoreCase));
        var standalone=new FilterSource {Id="standalone",Name="Standalone · show unmatched items"};
        sources.Insert(0,standalone);
        if(selected!=null) { sources.Remove(selected); sources.Insert(0,selected); }
        return sources.ToArray();
    }

    internal static string ReadSource(FilterSource source)
    {
        if(source==null) throw new IOException("Base filter unavailable. Choose another source.");
        if(source.Id=="standalone")return "";
        if(!Regular(source.Path)) throw new IOException("The selected base filter is missing or too large.");
        string text=File.ReadAllText(source.Path,Utf8);
        if(text.Contains(FilterEngine.Banner) || text.IndexOf('\0')>=0 ||
           !Regex.IsMatch(text,@"(?m)^[ \t]*(?:Show|Hide|Import)\b") ||
           Regex.IsMatch(text,@"(?im)^[ \t]*Import\s+""[^""\r\n]*Poe2 Overlay\.filter"""))
            throw new IOException("Choose a valid PoE2 base filter that does not import Poe2 Overlay.");
        // Ignore changing subscription metadata, but keep the actual filter intact.
        if(source.Id.StartsWith("online:"))
            text=Regex.Replace(text,@"\A(?:#(?:Online Item Filter|(?:name|version|realm|errors|hash|filterVersion|filterType|lastUpdate|monthTimeStamp):[^\n]*)\r?\n)+","");
        return text;
    }

    internal FilterState Load(FilterSource[] sources)
    {
        if (!File.Exists(StatePath))
        {
            var initial = new FilterState();
            initial.Options.Source=sources[0].Id;
            return initial;
        }
        if (!Regular(StatePath)) throw new IOException("Cannot read loot filter settings.");
        FilterState state;
        try {state=new JavaScriptSerializer().Deserialize<FilterState>(File.ReadAllText(StatePath,Utf8));}
        catch(ArgumentException ex){throw new IOException("Invalid loot filter settings.",ex);}
        catch(InvalidOperationException ex){throw new IOException("Invalid loot filter settings.",ex);}
        if(state==null || state.Options==null || state.Jackpot==null || state.Options.Rules==null ||
            state.BelowSince==null || state.Signals==null || state.Jackpot.Minimum<=0 ||
            !new[]{"ex","chaos","div"}.Contains(state.Jackpot.Unit)) throw new IOException("Invalid loot filter settings.");
        state.Options.Rules=new Dictionary<string,string>(state.Options.Rules,StringComparer.OrdinalIgnoreCase);
        return state;
    }

    internal void Save(FilterState state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StatePath));
        Atomic(StatePath,new JavaScriptSerializer().Serialize(state),false);
    }

    private static void Atomic(string path,string text,bool backup)
    {
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(tmp,text,Utf8);
            if (File.Exists(path)) File.Replace(tmp,path,backup ? path+".bak" : null);
            else File.Move(tmp,path);
        }
        finally { if(File.Exists(tmp)) File.Delete(tmp); }
    }

    private static string Digest(string text)
    {
        using(var hash=SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(Utf8.GetBytes(text)));
    }

    internal bool Publish(FilterState state, FilterRun result, string league)
    {
        if(!Directory.Exists(Root))throw new IOException("Open Path of Exile 2 once to create the filter folder.");
        string digest=Digest(result.Text);
        bool changed=true;
        if(File.Exists(Output))
        {
            if(!Regular(Output))throw new IOException("Poe2 Overlay.filter is not a regular file.");
            string old=File.ReadAllText(Output,Utf8);
            changed=old!=result.Text;
            if(changed && (!old.StartsWith(FilterEngine.Banner,StringComparison.Ordinal) ||
                !String.Equals(Digest(old),state.OutputHash,StringComparison.Ordinal)))
                throw new IOException("Poe2 Overlay.filter was edited outside the app. Rename it before updating.");
        }
        if(changed) Atomic(Output,result.Text,true);
        state.OutputHash=digest;
        state.League=league; state.LastFloor=state.Options.HideBelow; state.LastUnit=state.Options.Currency;
        state.BelowSince=result.BelowSince;
        state.Signals=result.Signals;
        state.LastSuccess=DateTime.UtcNow.Ticks;
        Save(state);
        return changed;
    }
}

internal sealed partial class OverlayApp
{
    private readonly System.Windows.Forms.Timer filterTimer=new System.Windows.Forms.Timer {Interval=30000};
    private readonly CancellationTokenSource filterStop=new CancellationTokenSource();
    private FilterStore filterStore;
    private FilterState filterState;
    private FilterSource[] filterSources;
    private FilterMarket filterMarket;
    private string filterLeague="", filterMessage="";
    private DateTime nextFilter, nextRequest;
    private bool filterBusy,filterQueued,filterStopped,filterExpired,filterFailed,filterDialog;

    private void StartLootFilter()
    {
        try
        {
            filterStore=FilterStore.Local();
            filterSources=filterStore.Sources();
            filterState=filterStore.Load(filterSources);
            if (!filterSources.Any(s=>s.Id==filterState.Options.Source))
                filterSources=filterSources.Concat(new[]{new FilterSource {Id=filterState.Options.Source,Name="Unavailable · select a base"}}).ToArray();
            desk.LootFilter.Setup(filterState.Options,filterSources,FilterCatalog.Build(null,null));
        }
        catch(Exception error)
        {
            desk.LootFilter.ShowStatus("Loot filter unavailable. "+error.Message,true,false);
            return;
        }
        desk.LootFilter.Apply+=delegate(FilterOptions options) {
            filterState.Options=options;
            UpdateFilter(true);
        };
        desk.LootFilter.JackpotRequested+=delegate{
            if(filterBusy) return;
            filterDialog=true;
            try
            {
                using(var form=new FilterJackpot(filterState,filterMarket))
                {
                    if(form.ShowDialog(desk)!=DialogResult.OK || filterBusy || filterStopped)return;
                    filterState.Jackpot=form.Result;
                }
            }
            finally { filterDialog=false; }
            UpdateFilter(true);
        };
        desk.LootFilter.UpdateNow+=delegate{ UpdateFilter(true); };
        desk.Favorites.LeagueResolved+=FilterLeagueChanged;
        desk.Favorites.LeagueChanged+=delegate{FilterLeagueChanged();};
        desk.Price.LeagueChanged+=delegate{FilterLeagueChanged();};
        filterTimer.Tick+=delegate{
            if (filterBusy || filterStopped || filterDialog)return;
            if (filterState.Options.Enabled && DateTime.UtcNow>=nextFilter) UpdateFilter(false);
            else if (!filterExpired && filterMarket!=null && !filterMarket.Fresh)
            {
                filterExpired=true;
                desk.LootFilter.ShowStatus("STALE quotes · "+filterMessage,true,false);
            }
        };
        desk.Shown+=delegate{
            filterTimer.Start();
            FilterLeagueChanged();
            if(!filterState.Options.Enabled)desk.LootFilter.ShowStatus("Hourly updates paused. Apply to build your filter.",false,false);
        };
    }

    private void FilterLeagueChanged()
    {
        string league=desk.Favorites.ResolvedLeague??"";
        if (String.Equals(filterLeague,league,StringComparison.OrdinalIgnoreCase)) return;
        filterLeague=league;
        filterMarket=null; nextRequest=DateTime.MinValue;
        desk.LootFilter.RefreshEntries(FilterCatalog.Build(null,null));
        if(filterState.Options.Enabled && league.Length>0) UpdateFilter(false);
        else desk.LootFilter.ShowStatus("Select a league and update to price these items.",true,filterBusy);
    }

    private async void UpdateFilter(bool manual)
    {
        if(filterStopped)return;
        if(filterBusy){filterQueued=true;return;}
        filterBusy=true; filterExpired=false;
        string league=filterLeague;
        bool alert=filterState.Options.Notify;
        var token=filterStop.Token;
        try
        {
            if(manual)filterStore.Save(filterState);
            if (String.IsNullOrWhiteSpace(league))throw new IOException("Select your league in Price check.");
            var source=filterSources.FirstOrDefault(s=>s.Id==filterState.Options.Source);
            if(source==null || source.Id!="standalone" && source.Path.Length==0)
                throw new IOException("Choose an available base filter.");
            desk.LootFilter.ShowStatus("Checking "+league+" prices and listing ranges…",false,true);
            string original=await Task.Run(()=>FilterStore.ReadSource(source),token);
            token.ThrowIfCancellationRequested();
            if(league!=filterLeague)return;
            FilterMarket data=filterMarket;
            if(data==null || data.League!=league || !data.Fresh || DateTime.UtcNow>=data.CheckedUtc.AddMinutes(5))
            {
                if(DateTime.UtcNow < nextRequest)
                    throw new IOException("Market refresh paused briefly. Try again at "+nextRequest.ToLocalTime().ToString("HH:mm")+".");
                nextRequest=DateTime.UtcNow.AddMinutes(2);
                data=await FilterMarket.Fetch(league,desk.Scout,token);
            }
            token.ThrowIfCancellationRequested();
            if(league!=filterLeague)return;
            var run=await Task.Run(()=>FilterEngine.Generate(filterState,data,original),token);
            token.ThrowIfCancellationRequested();
            if(league!=filterLeague)return;
            if (!manual && run.Partial && filterState.League==league &&
                ((data.Bases.Length==0 && filterState.Signals.Any(s=>s.Key.StartsWith("Gear:") &&
                  (s.Value.StartsWith("B")||s.Value.StartsWith("P")))) ||
                 (data.Uniques.Length==0 && filterState.Signals.Any(s=>s.Key.StartsWith("Unique:") && s.Value=="Potential"))))
                throw new IOException("STALE or missing gear data. Previous filter kept.");
            bool first=String.IsNullOrEmpty(filterState.OutputHash)||!File.Exists(filterStore.Output);
            bool changed=filterStore.Publish(filterState,run,league);
            filterMarket=data;
            desk.LootFilter.RefreshEntries(run.Entries);
            string action=first?"Select Poe2 Overlay in PoE2":changed?"Reload in PoE2":"Unchanged";
            filterMessage=DateTime.Now.ToString("HH:mm")+" · "+action+" · "+run.Summary;
            desk.LootFilter.ShowStatus(filterMessage,run.Partial,false);
            if(alert && changed) Notify(first ? "Loot filter ready. Select Poe2 Overlay under Game → Item Filter." :
                "Loot filter updated. "+(run.Changed>0?run.Changed+" item rules changed. ":"")+
                run.JackpotCount+" potential matches. Reload your filter in PoE2.");
            filterFailed=false;
        }
        catch(OperationCanceledException){ }
        catch(Exception ex)
        {
            if(!filterStopped && league==filterLeague)
            {
                string reason=ex is IOException || ex is UnauthorizedAccessException ? ex.Message : "Could not build filter. Check your source and try again.";
                filterMessage="Update paused · "+reason;
                desk.LootFilter.ShowStatus(filterMessage,true,false);
                if(alert && !filterFailed) Notify("Loot filter refresh failed. "+reason);
                filterFailed=true;
            }
        }
        finally
        {
            filterBusy=false;
            nextFilter=DateTime.UtcNow.AddHours(1);
            if(!filterStopped && filterQueued)
            {
                filterQueued=false;
                if(filterState.Options.Enabled) UpdateFilter(false);
            }
        }
    }

    private void StopLootFilter()
    {
        filterStopped=true;
        filterTimer.Dispose();
        filterStop.Cancel();
        filterStop.Dispose();
    }
}
