using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

internal sealed class FilterStore
{
    internal const string FileName = "Poe2 Overlay.filter";
    internal const int MaxBytes = 8000000;
    internal readonly string Root, StatePath, Output;
    private static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
    private static readonly Regex Import = new Regex(@"^Import[ \t]+""([^""]+)""(?:[ \t]+(Optional))?[ \t]*(?:#.*)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal FilterStore(string root, string statePath)
    {
        Root=root; StatePath=statePath; Output=Path.Combine(root,FileName);
    }

    internal static FilterStore Local()
    {
        return new FilterStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "My Games","Path of Exile 2"),Path.Combine(AppInfo.DataDirectory,"loot-editor.json"));
    }

    internal static bool Regular(string path)
    {
        var info = new FileInfo(path);
        return info.Exists && (info.Attributes & FileAttributes.ReparsePoint)==0 && info.Length<MaxBytes;
    }

    internal FilterSource[] Sources()
    {
        var sources=new List<FilterSource>();
        string active="";
        string config=Path.Combine(Root,"poe2_production_Config.ini");
        if (Regular(config))
        {
            string line=File.ReadLines(config).FirstOrDefault(s=>s.StartsWith("item_filter=",StringComparison.Ordinal));
            if(line!=null) active=line.Substring("item_filter=".Length).Trim().Trim('"');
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
            if (Directory.Exists(online) && (File.GetAttributes(online) & FileAttributes.ReparsePoint)==0)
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

    internal static string ReadSource(FilterSource source, bool inlineImports = false)
    {
        if(source==null) throw new IOException("Base filter unavailable. Choose another source.");
        if(source.Id=="standalone")return "";
        if(String.IsNullOrEmpty(source.Path)) throw new IOException("Choose an available base filter.");
        bool online=source.Id.StartsWith("online:",StringComparison.Ordinal);
        string path=Path.GetFullPath(source.Path);
        string root=Path.GetDirectoryName(path);
        if(online) root=Path.GetDirectoryName(root);
        int budget=inlineImports ? MaxBytes : -1;
        string text=ReadFilter(path,root,new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),ref budget);
        // Ignore changing subscription metadata, but keep the actual filter intact.
        if(online)
            text=Regex.Replace(text,@"\A(?:#(?:Online Item Filter|(?:name|version|realm|errors|hash|filterVersion|filterType|lastUpdate|monthTimeStamp):[^\n]*)\r?\n)+","");
        return text;
    }

    // Normal reads preserve Import lines. Profile exports expand each occurrence
    // in place, with a shared budget to bound repeated or nested dependencies.
    private static string ReadFilter(string path,string root,HashSet<string> visiting,HashSet<string> visited,ref int budget)
    {
        if(visiting.Count>=32 || !visiting.Add(path))
            throw new IOException("The base filter has a circular or excessively deep import.");
        if(!Regular(path)) throw new IOException("A filter is missing, too large or linked to another file.");
        string text=File.ReadAllText(path,Utf8);
        ValidateSource(text);
        bool expand=budget>=0;
        if(expand && (budget-=Utf8.GetByteCount(text))<0)
            throw new IOException("The combined base filter and imports are too large to share.");
        var expanded=expand ? new StringBuilder() : null;
        bool hasImports=false;
        using(var reader=new StringReader(text))
        {
            string line;
            while((line=reader.ReadLine())!=null)
            {
                string directive=line.TrimStart();
                if(!directive.StartsWith("Import",StringComparison.OrdinalIgnoreCase))
                {
                    if(expand) expanded.AppendLine(line);
                    continue;
                }
                hasImports=true;
                Match match=Import.Match(directive);
                if(!match.Success) throw new IOException("Invalid Import in the base filter.");
                string name=match.Groups[1].Value;
                string imported=root;
                foreach(string part in name.Split('\\','/'))
                {
                    if(String.IsNullOrWhiteSpace(part) || part.EndsWith(".",StringComparison.Ordinal) ||
                        part!=part.Trim() || part.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
                        throw new IOException("Imports must stay inside the PoE2 filter folder.");
                    imported=Path.Combine(imported,part);
                    if(Directory.Exists(imported) && (File.GetAttributes(imported)&FileAttributes.ReparsePoint)!=0)
                        throw new IOException("The base filter imports a linked folder.");
                }
                if(!name.EndsWith(".filter",StringComparison.OrdinalIgnoreCase) ||
                   String.Equals(imported,Path.Combine(root,FileName),StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Choose a .filter base that does not import Poe2 Overlay.");
                if(!expand && visited.Contains(imported) || match.Groups[2].Success && !File.Exists(imported)) continue;
                string dependency=ReadFilter(imported,root,visiting,visited,ref budget);
                if(expand) expanded.AppendLine(dependency);
            }
        }
        visiting.Remove(path);
        visited.Add(path);
        return expand && hasImports ? expanded.ToString() : text;
    }

    internal static void ValidateSource(string text)
    {
        if(String.IsNullOrWhiteSpace(text) || text.Contains(LootRules.Banner) || text.IndexOf('\0')>=0 ||
           !Regex.IsMatch(text,@"(?m)^[ \t]*(?:Show|Hide|Import)(?:[ \t#\r]|$)") ||
           Regex.IsMatch(text,@"(?im)^[ \t]*Import[ \t]+""[^""\r\n]*Poe2 Overlay\.filter"""))
            throw new IOException("Choose a valid PoE2 base filter that does not import Poe2 Overlay.");
    }

#if LOOT_FILTER
    // Legacy price-based generation is exercised only in the offline test build.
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

#endif

    internal static void Atomic(string path,string text,bool backup)
    {
        if(Utf8.GetByteCount(text)>=MaxBytes) throw new IOException("The filter or its settings are too large.");
        if(File.Exists(path) && !Regular(path)) throw new IOException("Cannot replace a linked or oversized file.");
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(tmp,text,Utf8);
            if (File.Exists(path)) File.Replace(tmp,path,backup ? path+".bak" : null);
            else File.Move(tmp,path);
        }
        finally { if(File.Exists(tmp)) File.Delete(tmp); }
    }

    internal static string Digest(string text)
    {
        using(var hash=SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(Utf8.GetBytes(text)));
    }

#if LOOT_FILTER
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
#endif
}
