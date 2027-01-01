using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;

// Offline tests. No market downloads, installed filters or saved state.
internal static class FilterTest
{
    private const string League = "Test league";
    private const string Source = "# Active filter\nShow\n    Class == \"Stackable Currency\"\n" +
        "    BaseType == \"New Test Orb\"\n    SetFontSize 33\n\nHide\n    BaseType \"Partial Test\"\n";
    private const string Shard = "Regal Shard";
    private const string Skill = "Uncut Skill Gem";
    private const string Belt = "Heavy Belt";

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static FilterState Settings()
    {
        return new FilterState {
            League = League, LastFloor = 2m,
            Options = new FilterOptions { HideBelow = 2m, Highlight = 5m },
            Jackpot = new JackpotOptions { Bases = true, Uniques = true, Minimum = 25m, Unit = "chaos" }
        };
    }

    private static FilterBase Band(string name, decimal value, int low = 1, int high = 0)
    {
        return new FilterBase { Name = name, Exalted = value, MinLevel = low, MaxLevel = high,
            Listings = 100, AsOfUtc = DateTime.UtcNow.Date };
    }

    private static FilterMarket Market(int ageSeconds = 0)
    {
        // Scout uses two quote units per exalted here. Exercise conversion,
        // a missing quote, a tiny stack value and separate levels of one gem.
        var prices = new Dictionary<string, double> {
            { "Exalted Orb", 2 }, { "Chaos Orb", 4 }, { "Divine Orb", 400 },
            { Shard, .6 }, { "Scroll of Wisdom", .00001 }, { "Orb of Augmentation", 14 },
            { Skill+" (Level 17)", 60 }, { Skill+" (Level 18)", 1 }
        };
        var items = new List<MarketItem>();
        foreach (var entry in FilterCatalog.Build(null,null).Where(e=>!e.Gear && e.Name!="Vaal Orb"))
        {
            double price;
            items.Add(new MarketItem { Text=entry.Name, CurrentPrice=prices.TryGetValue(entry.Name,out price) ? price : 6 });
        }
        foreach (var name in new[] { "New Test Orb", "Partial Test", "Market Only Orb", "Fake\"\nHide\n# injected" })
            items.Add(new MarketItem { Text=name, CurrentPrice=500 });
        DateTime now=DateTime.UtcNow;
        var stamp=MarketStamp.Read(new NameValueCollection { {"Age",ageSeconds.ToString()} },now);
        return new FilterMarket {
            League=League, CheckedUtc=now, Scout=new MarketSnapshot<MarketItem[]>(items.ToArray(),stamp),
            Bases=new[] { Band(Belt,1,1,79), Band(Belt,7,80,82), Band(Belt,50,83), Band("Unknown\"\nHide",100) },
            Uniques=new[] { Band(Belt,51), Band("Gold Ring",80), Band("Gold Ring",100), Band("Injected Base",500) }
        };
    }

    // Inspect only generated directives. Matching text in the original
    // filter must never satisfy an assertion about our own rules.
    private static string Managed(FilterRun run)
    {
        int end=run.Text.IndexOf(FilterEngine.Boundary,StringComparison.Ordinal);
        Check(end>0 && run.Text.StartsWith(FilterEngine.Banner,StringComparison.Ordinal),"Managed boundaries");
        return run.Text.Substring(0,end).Replace("\r","");
    }

    private static string[] Rules(FilterRun run, string name)
    {
        string exact="\nBaseType == \""+name+"\"\n";
        return Managed(run).Split(new[]{"\n\n"},StringSplitOptions.RemoveEmptyEntries)
            .Select(block=>String.Join("\n",block.Split('\n').Select(l=>l.Trim())
                .Where(l=>l.Length!=0 && !l.StartsWith("#",StringComparison.Ordinal)))+"\n")
            .Where(block=>block.Contains(exact)).ToArray();
    }

    private static void Catalog()
    {
        var catalog=FilterCatalog.Build(Source,new[] { "New Test Orb", "Partial Test", "Market Only Orb" });
        var items=catalog.ToDictionary(e=>e.Key,StringComparer.OrdinalIgnoreCase);
        Check(items["New Test Orb"].Stackable && !items.ContainsKey("Partial Test") &&
            !items.ContainsKey("Market Only Orb"),"New name without exact filter evidence");
        Check(items["Gear:"+Belt].Gear && !items["Gear:"+Belt].Stackable &&
            items["Gear:"+Belt].Conditions=="BaseType == \"Heavy Belt\"\nRarity <= Rare","Unsafe gear condition");
        Check(LootGear.Types.Count >= 994 && LootGear.Family(items["Gear:"+Belt]) == "Belts" &&
            LootGear.ExceptionalSockets(items["Gear:"+Belt]) == 0 &&
            LootGear.ExceptionalSockets(items["Gear:Storm Dagger"]) == 2 &&
            LootGear.ExceptionalSockets(items["Gear:Knight Armour"]) == 3,
            "Equipment catalog must preserve base families and exceptional socket thresholds");
        Check(items[Shard].Stackable && items["Uncut Support Gem (Level 5)"].Conditions==
            "BaseType == \"Uncut Support Gem\"\nGemLevel 5" && !items.ContainsKey(Skill) &&
            !items.ContainsKey("Uncut Support Gem (Level 18)"),"Gem or stack catalog");
    }

    private static void FirstScan(FilterRun run)
    {
        Check(run.Text.Replace("\r","").EndsWith(FilterEngine.Boundary+"\n"+Source,StringComparison.Ordinal),
            "Active source was changed or dropped");
        string managed=Managed(run);
        Check(!managed.Contains("injected") && !managed.Contains("Injected Base") &&
            !managed.Contains("Unknown\"") && !managed.Contains("Market Only Orb") && !managed.Contains("Partial Test"),
            "Unverified market text reached the generated grammar");
        Check(Rules(run,"New Test Orb").Length==1 && run.Entries.Single(e=>e.Key==Shard).Price==.3m,
            "Exact active-source item or exalted conversion");
        var shard=Rules(run,Shard);
        Check(shard.Length==3 && shard[0].Contains("StackSize >= 84\n") && shard[0].Contains("PlayAlertSound") &&
            shard[1].Contains("StackSize >= 17\n") && shard[1].Contains("MinimapIcon 1 Cyan") &&
            !shard[2].Contains("StackSize") && shard.All(s=>s.StartsWith("Show\n",StringComparison.Ordinal)),
            "First low sample or stack threshold rounding");
        var promoted=Rules(run,"Orb of Augmentation");
        Check(promoted.Length==2 && promoted[0].Contains("StackSize >= 4\n") &&
            !promoted[1].Contains("StackSize") && promoted[1].Contains("MinimapIcon 1 Cyan"),"Unit promotion");
        Check(Rules(run,"Divine Orb").Single().Contains("PlayAlertSound") &&
            Rules(run,"Vaal Orb").Single().StartsWith("Show\n",StringComparison.Ordinal),"Jackpot or missing quote");
    }

    private static void Delay(FilterState state, FilterMarket data, FilterRun first)
    {
        state.BelowSince=first.BelowSince;
        state.Signals=first.Signals;
        var repeat=FilterEngine.Generate(state,data,Source);
        Check(repeat.Changed==0 && repeat.Text==first.Text,"Cached sample unlocked hiding");
        state.BelowSince[Shard]=data.Scout.Stamp.SnapshotUtc.AddMinutes(-30).AddTicks(1).Ticks;
        Check(!Rules(FilterEngine.Generate(state,data,Source),Shard).Any(r=>r.StartsWith("Hide\n",StringComparison.Ordinal)),
            "Hid before thirty minutes");

        long old=DateTime.UtcNow.AddHours(-1).Ticks;
        foreach (var key in new[]{Shard,"Scroll of Wisdom",Skill+" (Level 18)"}) state.BelowSince[key]=old;
        var next=Market();
        var low=FilterEngine.Generate(state,next,Source);
        var shard=Rules(low,Shard);
        Check(shard.Length==4 && shard[2].Contains("StackSize >= 7\n") && shard[2].StartsWith("Show\n",StringComparison.Ordinal) &&
            shard[3]=="Hide\nBaseType == \"Regal Shard\"\n" && low.Changed>0,"Price floor or first-match ordering");
        Check(Rules(low,"Scroll of Wisdom").Single().StartsWith("Show\n",StringComparison.Ordinal),
            "Unrepresentable stack cutoff hid an item");
        var gems=Rules(low,Skill);
        Check(gems.All(r=>r.Contains("GemLevel ") && !r.Contains("StackSize")) &&
            gems.Single(r=>r.Contains("GemLevel 17\n")).Contains("PlayAlertSound") &&
            gems.Single(r=>r.Contains("GemLevel 18\n")).StartsWith("Hide\n",StringComparison.Ordinal),
            "Gem rules leaked between levels");
        next.League="Other league";
        Check(FilterEngine.Generate(state,next,Source).BelowSince[Shard]==next.Scout.Stamp.SnapshotUtc.Ticks,
            "Low history carried across leagues");
        next.League=League;
        state.Options.HideBelow=1m;
        Check(FilterEngine.Generate(state,next,Source).BelowSince[Shard]==next.Scout.Stamp.SnapshotUtc.Ticks,
            "Low history carried across threshold change");
    }

    private const string Day = "2026-02-14";

    private static string Table(params object[] items)
    {
        var json=new System.Web.Script.Serialization.JavaScriptSerializer();
        string row=json.Serialize(new { league=League, asOfDay=Day, windowDays=7, items=items });
        return "<script>self.__next_f.push("+json.Serialize(new object[]{1,"1:"+row+"\n"})+")</script>";
    }

    private static object Listing(string name, string type, string variant, int count, int price)
    {
        return new { uniqueKey=name+"::"+type, baseKey=type, baseEn=type, baseId="sample",
            nameEn=name, latestDay=Day, variant=variant, listings=count, p10Ex=price, medianEx=price+10 };
    }

    private static void ListingTables()
    {
        var now=new DateTime(2026,2,14,12,0,0,DateTimeKind.Utc);
        var token=System.Threading.CancellationToken.None;
        var bands=new Dictionary<string,object> {
            {"75-79", new { listings=100, p10Ex=7, p25Ex=10, medianEx=12, p75Ex=16 }},
            {"80", new { listings=29, p10Ex=90, p25Ex=95, medianEx=100, p75Ex=115 }},
            {"81", new { listings=50, p25Ex=40, medianEx=45, p75Ex=50 }},
            {"83+", new { listings=30, p10Ex=50, p25Ex=52, medianEx=60, p75Ex=75 }}
        };
        var table=Table(new { baseKind="normal", nameEn=Belt, cls="belts", latestDay=Day, bands=bands });
        var prices=BasePriceMarket.ReadFilterBases(table,League,now,token);
        Check(prices.Length==2 && prices.Any(b=>b.MinLevel==75 && b.MaxLevel==79 && b.Exalted==7) &&
            prices.Any(b=>b.MinLevel==83 && b.MaxLevel==0 && b.Exalted==50),
            "Normal bands used median, thin samples or missing P10");
        Check(BasePriceMarket.ReadFilterBases(table,League,now.AddDays(3),token).Length==0,
            "Expired gear table treated as current");

        // A second identity on the same base disqualifies it even when that
        // identity has too few listings for a price of its own.
        var standard=Table(Listing("First",Belt,"standard",70,70),Listing("Other","Gold Ring","standard",65,85));
        var hidden=Table(Listing("First",Belt,"unidentified",50,51),Listing("Second","Gold Ring","unidentified",2,100));
        var uniques=BasePriceMarket.ReadFilterUniques(standard,hidden,League,now,token);
        Check(uniques.Length==1 && uniques[0].Name==Belt && uniques[0].Exalted==51,
            "Unique ambiguity or lower unidentified quote lost");
    }

    private static void Equipment(FilterRun run)
    {
        var rules=Rules(run,Belt);
        var normal=rules.Where(r=>r.Contains("Rarity Normal\n")).ToArray();
        Check(normal.Length==2 && normal.All(r=>r.Contains("Corrupted False\n")) &&
            normal[0].Contains("ItemLevel >= 83\n") && !normal[0].Contains("ItemLevel <=") &&
            normal[0].Contains("PlayEffect Purple") && normal[1].Contains("ItemLevel >= 80\nItemLevel <= 82\n") &&
            normal[1].Contains("PlayEffect Cyan"),"Normal base price spread across item levels or rarities");
        var unique=rules.Single(r=>r.Contains("Rarity Unique\n"));
        Check(unique.Contains("Identified False\n") && unique.Contains("Corrupted False\n") &&
            unique.Contains("PlayEffect Purple") && Rules(run,"Gold Ring").Length==0 &&
            !run.Entries.Any(e=>e.Key=="Unique:Gold Ring"),"Ambiguous or unsafe unique promotion");
    }

    private static void Overrides(FilterMarket data)
    {
        var state=Settings();
        var manual=state.Options.Rules;
        manual["Divine Orb"]="Hide";
        manual[Shard]="Show";
        manual["Gear:"+Belt]="Hide";
        manual["Unique:"+Belt]="Show";
        manual["Unique:Gold Ring"]="Hide";
        manual["Missing Base"]="Hide";
        var run=FilterEngine.Generate(state,data,Source);
        Check(Rules(run,"Divine Orb").Single()=="Hide\nBaseType == \"Divine Orb\"\n" &&
            Rules(run,Shard).Single().StartsWith("Show\n",StringComparison.Ordinal),"Automatic prices overrode manual choice");
        var belt=Rules(run,Belt);
        Check(belt.Length==2 && belt.Any(s=>s=="Hide\nBaseType == \"Heavy Belt\"\nRarity <= Rare\n") &&
            belt.Any(s=>s.StartsWith("Show\nBaseType == \"Heavy Belt\"\nRarity Unique\n",StringComparison.Ordinal)) &&
            Rules(run,"Gold Ring").Length==0 && Rules(run,"Missing Base").Length==0,"Manual rule crossed gear or unique boundary");
    }

    private static void Reject(FilterMarket data)
    {
        try { FilterEngine.Generate(Settings(),data,Source); }
        catch (IOException) { return; }
        throw new InvalidOperationException("Generated a filter from stale or incomplete data");
    }

    private static void CurrencyUnits(FilterMarket data)
    {
        var state=Settings();
        state.Options.Currency="chaos";
        state.Jackpot.Unit="div";
        state.Jackpot.Minimum=1m;
        state.Jackpot.Inspect=true;
        var run=FilterEngine.Generate(state,data,Source);
        Check(Rules(run,Shard)[1].Contains("StackSize >= 34\n"),"Chaos stack cutoff");
        Check(run.JackpotCount==0 && run.Text.Contains("UnidentifiedItemTier >= 4") &&
            run.Text.Contains("ItemLevel >= 82") && run.Text.Contains("ItemLevel >= 60"),
            "Inspection marker treated as jackpot or incorrect divine threshold");
        state.Options.Currency="div";
        state.Options.HideBelow=0;
        state.Options.Highlight=1;
        run=FilterEngine.Generate(state,data,Source);
        Check(Rules(run,"Exalted Orb").Any(s=>s.Contains("StackSize >= 200\n")),"Divine conversion");
    }

    private static void Storage(FilterMarket data)
    {
        string temp=Path.Combine(Path.GetTempPath(),"Poe2Overlay-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        var store=new FilterStore(temp,Path.Combine(temp,"settings.json"));
        string input=Path.Combine(temp,"User.filter");
        try
        {
            File.WriteAllText(input,Source);
            var sources=store.Sources();
            var selected=sources.Single(s=>s.Path==input);
            var state=store.Load(sources);
            state.Options.Source=selected.Id;
            var original=FilterStore.ReadSource(selected);
            var first=FilterEngine.Generate(state,data,original);
            Check(store.Publish(state,first,League),"Initial publish");
            state=store.Load(sources);
            Check(!store.Publish(state,FilterEngine.Generate(state,data,original),League),"Unchanged rewrite");
            state.Options.Rules[Shard]="Show";
            var second=FilterEngine.Generate(state,data,original);
            Check(store.Publish(state,second,League) && File.ReadAllText(store.Output+".bak")==first.Text &&
                File.ReadAllText(input)==Source && store.Load(sources).Options.Rules[Shard]=="Show","Persistence and backup");
            File.AppendAllText(store.Output,"# Outside edit");
            bool refused=false;
            try {store.Publish(state,second,League);}
            catch(IOException){refused=true;}
            Check(refused && File.ReadAllText(store.Output).EndsWith("# Outside edit"),"Overwrote external changes");
        }
        finally
        {
            foreach(var file in new[]{store.Output,store.Output+".bak",store.StatePath,input})
                if(File.Exists(file))File.Delete(file);
            Directory.Delete(temp);
        }
    }

    [STAThread]
    public static int Main()
    {
        try
        {
            Catalog();
            LootRulesTest.Run();
            LootSamplesTest.Run();
            LootLabelMatchTest.Run();
            LootScreenReaderTest.Run();
            LootSelectionTest.Run();
            LootAlertFilesTest.Run();
            LootPresetFileTest.Run();
            LootPresetImportTest.Run();
            LootBaseSnapshotTest.Run();
            LootProfileFileTest.Run();
            LootApplyConflictTest.Run();
            LootPresetBulkTest.Run();
            LootLevelUpgradeTest.Run();
            LootReloadTest.Run();
            LootEditorTest.Run();
            ListingTables();
            var data=Market();
            var state=Settings();
            var first=FilterEngine.Generate(state,data,Source);
            FirstScan(first);
            Equipment(first);
            Delay(state,data,first);
            Overrides(data);
            CurrencyUnits(data);
            Storage(data);
            Reject(Market(1200));
            data.Scout=new MarketSnapshot<MarketItem[]>(data.Scout.Data.Where(i=>
                i.Text=="Chaos Orb" || i.Text=="Divine Orb" || i.Text=="Exalted Orb").ToArray(),data.Scout.Stamp);
            Reject(data);
            Console.WriteLine("PASS  Filter catalog, market freshness, delayed hiding, stacks, gems, gear and overrides");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
