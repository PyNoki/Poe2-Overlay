using System;
using System.Collections.Specialized;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

internal static class RitualTest
{
    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }

    private static ExpeditionRow Copy(ExpeditionRow row, string text)
    {
        Poe2ClipboardItem copy;
        Check(Poe2ClipboardItem.TryParse(text, out copy), "Copy not recognized");
        return RitualItem.Confirm(row, copy);
    }

    private static void ManualRitualCheck()
    {
        // Uneven cell sizes are normal at the game's native UI scale.
        var board = new Rectangle(57, 44, 795, 662);
        Poe2ClipboardItem copy;
        Check(Poe2ClipboardItem.TryParse("Item Class: Gloves\nRarity: Unique\nMaligaro's Virtuosity\nFine Bracers\n--------\nItem Level: 82", out copy), "Glove text");
        var empty = new ExpeditionResult[0];
        var point = new Point(board.Left + 23, board.Top + 43);
        Check(RitualItem.ApplyCopy(board, empty, board.Location, null) == null &&
            RitualItem.ApplyCopy(board, empty, new Point(board.Right, board.Top), copy) == null,
            "Invalid copy or cursor accepted");
        var added = RitualItem.ApplyCopy(board, empty, point, copy);
        Check(added.Length == 1 && added[0].Ritual.Confirmed && added[0].Ritual.Slot == "A1" &&
            added[0].Ritual.Fallback() == "UniqueArmours" && added[0].Ritual.Name == "Maligaro's Virtuosity",
            "Cannot add a missed item");
        var scanned = new ExpeditionPricing("Test", added).Evaluate();
        var repeat = RitualItem.ApplyCopy(board, scanned, new Point(board.Left + 65, board.Top), copy);
        Check(repeat.Length == 1 && repeat[0].Bounds == added[0].Bounds, "Duplicate manual item");
        var gear = new ExpeditionRow(new Rectangle(board.Location, new Size(133, 132)), "Check item",
            new RitualItem { Slot = "A1", Verify = true });
        var checkedGear = RitualItem.ApplyCopy(board, new[] { gear.Ritual.Result(gear) },
            new Point(board.Left + 132, board.Top + 131), copy);
        Check(checkedGear.Length == 1 && checkedGear[0].Bounds == gear.Bounds && checkedGear[0].Ritual.Confirmed,
            "Copy in the bottom right of a large item lost its bounds");
        Check(Poe2ClipboardItem.TryParse("Item Class: Charms\nRarity: Unique\nArakaali's Gift\nAntidote Charm\n--------\nItem Level: 84", out copy), "Charm text");
        var updated = RitualItem.ApplyCopy(board, scanned, new Point(board.Left + 133, board.Top), copy);
        Check(updated.Length == 2 && updated[1].Ritual.Slot == "C1" && updated[1].Ritual.Fallback() == "UniqueCharms",
            "Charm copy at a rounded grid seam");
        Check(new RitualItem { Category = "flask", BaseType = "Antidote Charm" }.Fallback() == "UniqueCharms" &&
            new RitualItem { Category = "flask", BaseType = "Ultimate Life Flask" }.Fallback() == "UniqueFlasks",
            "Charm and flask price feeds");
        var market = new ExpeditionPricing("Test", updated);
        var stamp = MarketStamp.Read(new NameValueCollection { { "Age", "0" } }, DateTime.UtcNow);
        market.Add("Maligaro's Virtuosity", 12, "Scout", stamp);
        market.Add("Arakaali's Gift", 1, "Scout", stamp);
        market.Add("Arakaali's Gift", 3, "poe.ninja", stamp.FailedRefresh(), null, true);
        Check(market.Evaluate()[1].Total == 1, "Stale charm feed replaced a fresh price");
        market.Add("Arakaali's Gift", 1.9994m, "poe.ninja", stamp, null, true);
        var result = market.Evaluate();
        Check(result[0].Best && result[0].Total == 12 && result[1].Source == "poe.ninja" &&
            result[1].Total == 1.9994m && RitualOverlay.Format(result[1], true) == "2 ex", "Fresh charm quote or rounding");
        market.Add("Arakaali's Gift", .83m, "poe.ninja", stamp, null, true);
        Check(market.Evaluate()[1].Total == .83m, "Cheaper charm quote ignored");
    }

    private static void Pricing()
    {
        var leagues = new[] {
            new MarketLeague { Value = "HC Example", IsCurrent = true },
            new MarketLeague { Value = "SSF Example", IsCurrent = true },
            new MarketLeague { Value = "Example", IsCurrent = true }
        };
        Check(MarketLeague.Pick(leagues, "") == leagues[2] && MarketLeague.Pick(leagues, "hc example") == leagues[0] &&
            MarketLeague.Pick(leagues, "Unknown") == null, "League selection for shared rewards");
        var stamp = MarketStamp.Read(new NameValueCollection { { "Age", "0" } }, DateTime.UtcNow);
        var cells = new Rectangle(40, 100, 792, 660);
        var slot = new ExpeditionRow(new Rectangle(40,100,66,66), "",
            new RitualItem { Slot = "A1", Name = "Check item", Verify = true });
        var confirmed = Copy(slot, "Item Class: Stackable Currency\nRarity: Currency\nDivine Orb\n--------\nStack Size: 2/10");
        var gem = Copy(slot, "Item Class: Uncut Gems\nRarity: Currency\nUncut Support Gem\n--------\nLevel: 5");
        Check(gem.Ritual.Name == "Uncut Support Gem (Level 5)", "Copied gem level lost");
        var rare = Copy(slot, "Item Class: Body Armours\nRarity: Rare\nStorm Keep\nIron Cuirass\n--------\nItem Level: 85");
        var unique = Copy(slot, "Item Class: Body Armours\nRarity: Unique\nEdyrn's Tusks\nIron Cuirass\n--------\nItem Level: 85");
        var upgraded = Copy(slot, "Item Class: Body Armours\nRarity: Unique\nEdyrn's Tusks\nRuneforged Iron Cuirass\n--------\nItem Level: 85");
        Check(rare.Ritual.Unpriced && upgraded.Ritual.Unpriced && unique.Ritual.Fallback() == "UniqueArmours" &&
            unique.Ritual.BaseType == "Iron Cuirass", "Incorrect gear identification");
        var other = new ExpeditionRow(new Rectangle(106,100,66,66), "Omen of Test",
            new RitualItem { Name = "Omen of Test", Slot = "B1", Quantity = 3, Category = "ritual" });
        Check(other.Ritual.Fallback() == "Ritual", "Omen category");
        var missing = new ExpeditionRow(new Rectangle(172,100,66,66), "No quote",
            new RitualItem { Name = "No quote", Slot = "C1", Quantity = 1 });
        var stale = new ExpeditionRow(new Rectangle(238,100,66,66), "Old",
            new RitualItem { Name = "Old", Slot = "D1", Quantity = 1 });
        var market = new ExpeditionPricing("Test", new[] { confirmed, other, missing, stale });
        market.AddScout(new[] {
            new MarketItem {Text="Exalted Orb", CurrentPrice=2}, new MarketItem {Text="Divine Orb", CurrentPrice=400},
            new MarketItem {Text="Omen of Test", CurrentPrice=10}
        },stamp);
        market.Add("Old", 5000m, "Test", stamp.FailedRefresh());
        var results = market.Evaluate();
        Check(results[0].Best && results[0].Total == 400 && results[0].DivineTotal == 2 &&
            RitualOverlay.Format(results[0],false) == "2 div" && results[0].Row.Ritual.Confirmed, "Copied stack and units");
        Check(results[1].Total == 15 && results[3].Stale && !results[3].Best &&
            !results[2].Total.HasValue, "Stale or unknown outranked current quote");
        var uncertain = new ExpeditionPricing("Test", new[] { slot, other, rare, upgraded });
        uncertain.Add("Omen of Test",2,"Test",stamp);
        uncertain.Add("Check item",50,"Test",stamp);
        uncertain.Add("Iron Cuirass",50,"Test",stamp);
        uncertain.Add("Edyrn's Tusks",50,"Test",stamp);
        var onlyOne = uncertain.Evaluate();
        Check(!onlyOne.Any(r => r.Best) && onlyOne.Count(r => r.Total.HasValue)==1, "Uncertain or rare item ranked");
        Rectangle area;
        using (var layer = RitualOverlay.Render(new Size(1920,1080),cells,results,5,out area))
            Check(area.Width > cells.Width && layer.GetPixel(0,0).A == 0, "Overlay position or transparency");
        using (var layer = RitualOverlay.Render(new Size(940,900),cells,onlyOne,0,out area))
            Check(area.Right <= 940 && area.Bottom <= 900, "Narrow view clipping");
        var serializer = new XmlSerializer(typeof(ShopSettings));
        using (var data = new StringReader("<ShopSettings><ExpeditionF6>false</ExpeditionF6></ShopSettings>"))
        {
            var settings = (ShopSettings)serializer.Deserialize(data);
            Check(!settings.ExpeditionF6 && settings.ExpeditionTradeGems && settings.RitualHighlightEx == 5,
                "Settings migration");
        }
        Check(ExpeditionPricing.Expire(results, DateTime.UtcNow.AddMinutes(11)) &&
            !results.Any(r=>r.Best), "Expiry did not clear highlighted winner");
    }

    private static void CompactStash()
    {
        var slot = new Rectangle(94, 180, 38, 38);
        var grid = new StashGrid { Kind = "Idols", Bounds = new Rectangle(35, 65, 400, 400), Cells = new[] { slot } };
        var item = new RitualItem { Name = "Check item", Verify = true };
        var rows = new[] { item.Result(new ExpeditionRow(slot, "", item)) };
        foreach (var client in new[] { new Size(1280, 720), new Size(1920, 1080), new Size(680, 800) })
        {
            Rectangle area;
            using (var layer = StashOverlay.Render(client, grid.Bounds, rows, out area, grid, "F9"))
            {
                Check(new Rectangle(Point.Empty, client).Contains(area), "Stash card outside the client");
                Check(area.Right - grid.Bounds.Right >= 380 || area.Bottom - grid.Bounds.Bottom >= 200,
                    "Reduced stash UI shrank the summary or covered slots");
                int x = slot.Left + slot.Width / 2 - area.Left;
                Check(layer.GetPixel(x, slot.Top + slot.Height / 2 - area.Top).A == 0 &&
                    layer.GetPixel(x, slot.Bottom - 10 - area.Top).A > 200,
                    "Compact verification marker missing or covering the slot artwork");
            }
        }
    }

    private static void StashChecks()
    {
        CompactStash();
        CheckOwnerlessSlots();
        CheckEssenceCopy();
        var grid = new StashGrid { Bounds = new Rectangle(16,53,801,801),
            Cells = new[] { new Rectangle(50,70,76,76), new Rectangle(127,70,76,76) } };
        var pt = new Point(72,104);
        var empty = new ExpeditionResult[0];
        Check(new StashValue(empty).Total == 0, "Empty stash");
        Poe2ClipboardItem copy;
        Check(Poe2ClipboardItem.TryParse("Item Class: Socketable\nRarity: Currency\nLesser Desert Rune\n--------\nStack Size: 12/5000", out copy),
            "Rune clipboard text");
        Check(StashReader.ApplyCopy(grid,empty,Point.Empty,copy)==null,"Outside the storage slots");
        Poe2ClipboardItem large;
        Check(Poe2ClipboardItem.TryParse("Item Class: Socketable\nRarity: Currency\nLesser Desert Rune\n--------\nStack Size: 1,234/5,000",out large)
            && large.StackCount == 1234,"Thousands separator in copied stack");
        using (var covered = new Bitmap(80,80))
            Check(StashStack.Read(covered,new Rectangle(0,0,76,76))<0,"Covered stack considered empty");
        var inserted = StashReader.ApplyCopy(grid,empty,pt,copy);
        var checkedRows = StashReader.ApplyCopy(grid,new ExpeditionPricing("Test",inserted).Evaluate(),pt,copy);
        Check(checkedRows.Length==1 && checkedRows[0].Ritual.Confirmed && checkedRows[0].Ritual.Quantity==12 &&
            checkedRows[0].Ritual.Category=="runes", "Duplicate or incorrect copied stack");
        var rows = checkedRows.Concat(new[] {
            new ExpeditionRow(grid.Cells[1],"",new RitualItem { Name="Desert Rune",Quantity=11 }),
            new ExpeditionRow(Rectangle.Empty,"",new RitualItem { Name="Uncertain",Quantity=2,Verify=true }),
            new ExpeditionRow(Rectangle.Empty,"",new RitualItem { Name="Unknown",Quantity=1 })
        }).ToArray();
        var pricing = new ExpeditionPricing("Test", rows);
        var stamp = MarketStamp.Read(new NameValueCollection { { "Age", "0" } }, DateTime.UtcNow);
        pricing.Add("Lesser Desert Rune",1.125m,"Test",stamp,270m);
        pricing.Add("Desert Rune",100m,"Test",stamp.FailedRefresh(),270m);
        pricing.Add("Uncertain",80m,"Test",stamp,270m);
        var results = pricing.Evaluate();
        var partial = new StashValue(results);
        Check(partial.Partial && partial.Total==13.5m && partial.Divines==.05m && partial.Quantity==12 &&
            partial.Stale==1 && partial.Verify==1 && partial.Missing==1, "Stale, missing or uncertain stash total");
        Rectangle area;
        using (var frame = new Bitmap(1780,1200))
        using (var img = StashOverlay.Render(frame.Size,grid.Bounds,results,out area,grid))
        {
            Check(area.Right<=1780 && area.Bottom<=1200,"Stash overlay bounds");
            using (var g = Graphics.FromImage(frame))
                foreach (var cell in grid.Cells)
                {
                    g.FillRectangle(Brushes.Goldenrod,cell);
                    g.FillEllipse(Brushes.MidnightBlue,Rectangle.Inflate(cell,-18,-18));
                }
            CheckStashVisibility(frame,grid,img,area,"Synthetic stash");
        }
        Check(ExpeditionPricing.Expire(results, DateTime.UtcNow.AddMinutes(11)) &&
            !new StashValue(results).Total.HasValue, "Expired subtotal shown as zero");
    }

    private static void CheckOwnerlessSlots()
    {
        var cell = new Rectangle(50, 70, 72, 72);
        var missing = new Rectangle(126, 70, 72, 72);
        var uncertain = new RitualItem { Name = "Check item", Verify = true };
        var row = new ExpeditionRow(cell, "", uncertain);
        var scan = new[] { uncertain.Result(row) };
        var grid = new StashGrid { Kind = "Currency", Cells = new Rectangle[51] };
        grid.Cells[10] = cell;
        grid.Cells[11] = missing;
        Check(StashReader.ExpectedCopyName(grid, scan, cell) == "Greater Exalted Orb" &&
            StashReader.ExpectedCopyName(grid, scan, missing) == null &&
            StashReader.ExpectedCopyName(grid, scan, Rectangle.Empty) == null,
            "Ownerless currency copy must target an occupied slot of the exact tier");
        grid = new StashGrid { Kind = "Runes", Cells = new Rectangle[67] };
        grid.Cells[0] = cell;
        Check(StashReader.ExpectedCopyName(grid, scan, cell) == "Lesser Desert Rune", "Fixed rune slot name");
        const string heading = "Item Class: Socketable\nRarity: Currency\nLesser Desert Rune\n--------\n";
        Poe2ClipboardItem copy;
        Check(Poe2ClipboardItem.TryParse(heading + "Stack Size: 1,234/5,000", out copy) &&
            StashReader.StackCopyProblem("Lesser Desert Rune", copy) == null &&
            StashReader.StackCopyProblem("Greater Desert Rune", copy) != null,
            "Ownerless copy must match the precise item tier");
        foreach (string stack in new[] { "", "Stack Size: 0/10", "Stack Size: ?/10" })
            Check(Poe2ClipboardItem.TryParse(heading + stack, out copy) &&
                StashReader.StackCopyProblem("Lesser Desert Rune", copy) != null,
                "Default count of one must not verify an unreadable stack");
        var known = new RitualItem { Name = "Divine Orb", Verify = true };
        var flex = new[] { known.Result(new ExpeditionRow(cell, known.Name, known)) };
        foreach (string kind in new[] { "Currency", "Essence" })
        {
            grid = new StashGrid { Kind = kind, Cells = new Rectangle[kind == "Currency" ? 51 : 86] };
            grid.Cells[kind == "Currency" ? 37 : 82] = cell;
            Check(StashReader.ExpectedCopyName(grid, scan, cell) == null, "Unknown flexible slot accepted");
            Check(StashReader.ExpectedCopyName(grid, flex, cell) == "Divine Orb",
                "Known flexible slot with unreadable quantity rejected");
        }
    }

    private static void CheckEssenceCopy()
    {
        const string name = "Perfect Essence of Thawing";
        var grid = new StashGrid { Kind = "Essence", Cells = new Rectangle[86] };
        grid.Cells[26] = new Rectangle(166, 141, 42, 42);
        grid.Cells[27] = new Rectangle(210, 141, 42, 42);
        var neighbor = new ExpeditionRow(grid.Cells[26], "", new RitualItem {
            Slot = "E27", Name = StashReader.NameAt(26, grid.Kind), Quantity = 4, Category = "essences" });
        var unknown = new ExpeditionRow(grid.Cells[27], "", new RitualItem { Slot = "E28", Verify = true });
        var feed = new[] { new MarketItem { Text = "Exalted Orb", CurrentPrice = 2 },
            new MarketItem { Text = neighbor.Ritual.Name, CurrentPrice = 6 },
            new MarketItem { Text = name, CurrentPrice = 9 } };
        var stamp = MarketStamp.Read(new NameValueCollection { { "Age", "0" } }, DateTime.UtcNow);
        var scan = new ExpeditionPricing("Test", new[] { unknown, neighbor });
        scan.AddScout(feed, stamp);
        var results = scan.Evaluate();
        var before = new StashValue(results);
        Check(before.Verify == 1 && before.Total == 12m, "Uncertain Essence included before verification");
        Check(StashReader.ExpectedCopyName(grid, results, unknown.Bounds) == name &&
            StashReader.ExpectedCopyName(grid, results, neighbor.Bounds) == null,
            "Only the uncertain Perfect Essence slot should accept an ownerless copy");
        foreach (int count in new[] { 1, 7 })
        {
            Poe2ClipboardItem copy;
            Check(Poe2ClipboardItem.TryParse("Item Class: Stackable Currency\r\nRarity: Currency\r\n" + name +
                "\r\n--------\r\nStack Size: " + count + "/10", out copy) && copy.StackCount == count, "Essence stack copy");
            if (count == 1)
            {
                var watch = new SlotCopyWatch();
                watch.Arm(101, false);
                watch.Poll(101, unknown.Bounds, false, false, CopySource.Unknown);
                var signal = watch.Poll(102, unknown.Bounds, false, false, CopySource.Unknown);
                string expected = StashReader.ExpectedCopyName(grid, results, unknown.Bounds);
                Check(signal == CopySignal.Unattributed && SlotCopyWatch.Accepts(102, 102, signal) &&
                    StashReader.StackCopyProblem(expected, copy) == null, "Missed Ctrl+C with no clipboard owner");
            }
            var rows = StashReader.ApplyCopy(grid, results, new Point(240, 172), copy);
            Check(rows != null && rows.Length == 2 && rows.Contains(neighbor), "Essence copy duplicated or replaced a neighbor");
            var item = rows.Single(r => r.Bounds == grid.Cells[27]).Ritual;
            Check(item.Slot == "E28" && item.Name == name && item.Confirmed && !item.Verify &&
                item.Quantity == count && item.Fallback() == "Essences", "Essence verification lost its slot or tier");
            var refresh = new ExpeditionPricing("Test", rows);
            refresh.AddScout(feed, stamp);
            results = refresh.Evaluate();
            Check(StashReader.ExpectedCopyName(grid, results, unknown.Bounds) == null,
                "Ownerless copy could replace a verified Essence");
            var after = new StashValue(results);
            Check(!after.Partial && after.Quantity == 4 + count && after.Total == 12m + count * 4.5m,
                "Verified Essence did not update the stash estimate");
        }
    }

    internal static void CheckStashVisibility(Bitmap frame, StashGrid grid, Bitmap layer, Rectangle area,
        string label, Bitmap otherTab = null)
    {
        var tracking = StashVisibility.Create(frame,grid);
        Check(tracking != null,label+" missing stash samples");
        Rectangle bounds = tracking.Bounds;
        using (var patch = new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format24bppRgb))
        {
            Check(!tracking.Matches(patch),label+" prices survived a closed stash");
            using (var g = Graphics.FromImage(patch))
                g.DrawImageUnscaled(frame,-bounds.X,-bounds.Y);
            Check(tracking.Matches(patch),label+" original stash disappeared");
            using (var g = Graphics.FromImage(patch))
                g.DrawImageUnscaled(layer,area.X-bounds.X,area.Y-bounds.Y);
            Check(tracking.Matches(patch),label+" price badges hid the stash");
            using (var g = Graphics.FromImage(patch))
            {
                if (otherTab != null)
                {
                    g.Clear(Color.Black);
                    g.DrawImageUnscaled(otherTab,-bounds.X,-bounds.Y);
                }
                else
                    foreach (var cell in grid.Cells)
                        g.FillRectangle(Brushes.Crimson,cell.X-bounds.X,cell.Y-bounds.Y,cell.Width,cell.Height);
            }
            Check(!tracking.Matches(patch),label+" prices survived a tab change");
        }
    }

    private static void StashScreenshot(Bitmap source)
    {
        string counts = "325304315" + "103334116" + "103002014" + "001115104" + "000001" +
            "0000000" + "100000000" + "000000000";
        Check(RitualGrid.Find(source)==null, "Stash identified as Ritual");
        Check(RitualGrid.FindVendorAsync(source).Result == null, "Stash identified as a vendor");
        foreach (double scale in new[]{1.0,.75,1.25,1.5})
        {
            int w=(int)(source.Width*scale), h=(int)(source.Height*scale);
            using (var frame = new Bitmap(w+135,h+122,PixelFormat.Format24bppRgb))
            {
                using(var g=Graphics.FromImage(frame))
                {
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.DrawImage(source,new Rectangle(121,46,w,h));
                }
                var grid=StashGrid.Find(frame);
                Check(grid!=null && grid.Cells.Length==67, "No Runes layout");
                var rows=StashReader.Read(frame,grid);
                Check(rows.Length==29,"Wrong occupied stack count");
                foreach (var row in rows)
                {
                    int index=Array.IndexOf(grid.Cells,row.Bounds);
                    Check(index>=0 && counts[index]>'0' && (row.Ritual.Verify || row.Ritual.Quantity==counts[index]-'0'),
                        "Wrong stack at "+row.Ritual.Slot);
                }
                int recognized=rows.Count(r=>!r.Ritual.Verify);
                Console.WriteLine("{0}x   {1}/29 stacks, {2} runes",scale,recognized,rows.Sum(r=>r.Ritual.Quantity));
                if (scale==1)
                {
                    Check(recognized==29 && rows.Sum(r=>r.Ritual.Quantity)==74,"Uncertain native stash");
                    Check(rows[12].Ritual.Name=="Greater Body Rune" && rows[27].Ritual.Name=="Greater Charging Rune" &&
                        rows[28].Ritual.Name=="Thane Leld's Rune of Spring","Incorrect rune identities");
                }
            }
        }
    }

    private static void TabScreenshot(Bitmap source, string kind, Bitmap otherTab)
    {
        Check(RitualGrid.Find(source)==null,kind+" mistaken for Ritual");
        Check(RitualGrid.FindVendorAsync(source).Result == null, kind + " mistaken for a vendor");
        CheckTab(source, kind, "native", true, otherTab);
        foreach (double scale in new[] { 1.0, .75, .8, 1.25, 1.3 })
        {
            int w=(int)Math.Round(source.Width*scale), h=(int)Math.Round(source.Height*scale);
            using (var frame = new Bitmap(w+208,h+160,PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(frame))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(source,new Rectangle(107,58,w,h));
                }
                CheckTab(frame, kind, scale+"x translated", scale==1);
            }
        }
    }

    private static void CheckTab(Bitmap frame, string kind, string sample, bool native, Bitmap otherTab = null)
    {
        string label = kind+" "+sample;
        var grid = StashGrid.FindAnyAsync(frame).GetAwaiter().GetResult();
        Check(grid!=null && grid.Kind==kind, label+" wrong tab");
        var rows = StashReader.Read(frame,grid);
        var known = rows.Where(r=>!r.Ritual.Verify).ToArray();
        int units = rows.Sum(r=>r.Ritual.Quantity);
        Console.WriteLine("{0}  {1}/{2} recognized, {3} units",label,known.Length,rows.Length,units);
        Check(rows.Select(r=>r.Bounds).Distinct().Count()==rows.Length &&
            rows.All(r=>grid.Cells.Contains(r.Bounds)),label+" duplicate or misplaced item");

        if (kind=="Gem")
        {
            Check(rows.Length==53 && known.Length==50 && units==53,label+" visible gem count");
            int[] counts={1,13,12,9,8,7};
            for(int i=0; i<counts.Length; i++)
            {
                string name="Uncut Skill Gem (Level "+(19-i)+")";
                Check(known.Count(r=>r.Ritual.Name==name && r.Ritual.Quantity==1 &&
                    r.Ritual.Category=="uncutgems")==counts[i],label+" "+name);
            }
            Check(rows.Where(r=>r.Ritual.Verify).Select(r=>r.Ritual.Slot)
                .SequenceEqual(new[]{"G36","G45","G46"}),label+" cut gems misidentified");

            // A hand-checked cut gem must not acquire the same-level uncut price.
            Poe2ClipboardItem copy;
            Check(Poe2ClipboardItem.TryParse("Item Class: Skill Gems\nRarity: Gem\nSpark\n--------\nLevel: 15",
                out copy),"Cut gem copy");
            var edited=StashReader.ApplyCopy(grid,new ExpeditionResult[0],rows[35].Bounds.Location,copy);
            Check(edited!=null && edited.Length==1 && edited[0].Ritual.Confirmed &&
                edited[0].Ritual.Unpriced && edited[0].Ritual.Quantity==1,label+" cut gem eligible for pricing");
            var prices=new ExpeditionPricing("Test",edited);
            prices.Add("Spark",100m,"Test",MarketStamp.Read(new NameValueCollection{{"Age","0"}},DateTime.UtcNow));
            Check(!prices.Evaluate()[0].Total.HasValue,label+" priced cut gem");
        }
        else
        {
            bool currency=kind=="Currency";
            int[] amounts = currency ? new[] {
                89,36,2,83,55,4,7,6,0,108,5,0,129,1,0, 54,23,1,0,0,6,0,0,
                11,4,0,24,11,34,24,8,46,5,0,8,9,0, 13,1
            } : new[] {
                0,1,5,4, 1,0,13,1, 0,1,4,1, 1,1,3,1, 2,0,12,1,
                1,0,5,0, 0,1,9,2, 0,0,3,1, 0,0,8,1, 0,0,2,0,
                0,0,2,0, 1,1,8,1, 0,1,1,0, 0,0,2,0, 0,0,5,0,
                0,0,5,0, 1,0,3,1, 0,0,0,0, 0,0,3,1
            };
            Check(grid.Cells.Length==(currency?51:86) && rows.Length==(currency?29:41),label+" slot count");
            Check(known.Length>=rows.Length-(native?0:1),label+" too many uncertain stacks");
            if (native) Check(units==(currency?807:121),label+" total units");
            foreach (var row in rows)
            {
                int i=Array.IndexOf(grid.Cells,row.Bounds);
                var item=row.Ritual;
                Check(i<amounts.Length && amounts[i]>0 &&
                    (item.Quantity==amounts[i] || item.Verify && item.Quantity==0),label+" quantity at "+item.Slot);
            }
            string[] expected=currency ? new[] {
                "C01=Orb of Transmutation", "C03=Perfect Orb of Transmutation", "C10=Exalted Orb",
                "C13=Chaos Orb", "C21=Divine Orb", "C31=Glassblower's Bauble", "C36=Chance Shard",
                "F1=Verisium", "F2=Incurable Hide"
            } : new[] {
                "E02=Essence of the Body", "E04=Perfect Essence of the Body", "E05=Lesser Essence of the Mind",
                "E19=Greater Essence of Insulation", "E28=Perfect Essence of Thawing",
                "E47=Greater Essence of Abrasion", "E76=Perfect Essence of Opulence"
            };
            foreach (var identity in expected)
                Check(rows.Any(r=>r.Ritual.Slot+"="+r.Ritual.Name==identity),label+" expected "+identity);
        }

        // Offer every label a fresh quote, even placeholders, to verify that
        // unreadable stacks and uncertain gems stay out of the subtotal.
        var market=new ExpeditionPricing("Test",rows);
        var stamp=MarketStamp.Read(new NameValueCollection{{"Age","0"}},DateTime.UtcNow);
        foreach (var row in rows) market.Add(row.Ritual.Name,1m,"Test",stamp,300m);
        var results=market.Evaluate();
        var value=new StashValue(results);
        Check(results.All(r=>r.Total.HasValue==!r.Row.Ritual.Verify) &&
            value.Quantity==known.Sum(r=>r.Ritual.Quantity) && value.Total==value.Quantity,
            label+" uncertain item or wrong stack in subtotal");
        Check(value.Divines.HasValue && Math.Abs(value.Divines.Value-value.Quantity/300m)<.000001m,
            label+" incorrect Divine conversion");
        if (kind=="Gem")
        {
            var groups=value.GemGroups();
            Check(groups.Length==6 && groups[0].Quantity==13 && groups.Sum(r=>r.Total)==50,
                label+" missing or duplicated wrapped gems");
        }
        Rectangle area;
        using (var layer=StashOverlay.Render(new Size(frame.Width+1100,frame.Height),grid.Bounds,results,out area,grid))
        {
            Check(area.Contains(grid.Bounds),label+" clipped stash");
            CheckStashVisibility(frame,grid,layer,area,label,otherTab);
        }
        ExpeditionPricing.Expire(results,DateTime.UtcNow.AddMinutes(11));
        var expired=new StashValue(results);
        Check(expired.Priced.All(r=>r.Source=="Exchange unit") && expired.Stale>0 &&
            !expired.Divines.HasValue,label+" stale value or conversion included");
    }

    private static void RerollChecks()
    {
        var bounds = new Rectangle(186, 323, 796, 662);
        var panel = new RitualGrid { Bounds = bounds, RerollAvailable = true };
        var button = new Point(285, 266);
        Check(RitualReroll.OnButton(panel, button) && !RitualReroll.OnButton(panel, bounds.Location) &&
            !RitualReroll.OnButton(panel, new Point(880,266)), "Reroll button boundaries");
        panel.RerollAvailable = false;
        Check(!RitualReroll.OnButton(panel, button) && !RitualReroll.OnButton(null, button), "Disabled reroll");
        var cell = new Rectangle(bounds.Location, new Size(66,66));
        var old = new[] { new ExpeditionRow(cell, "Old", new RitualItem { Slot = "A1", Name = "Old", Quantity = 1 }) };
        var next = new[] { new ExpeditionRow(cell, "New", new RitualItem { Slot = "A1", Name = "New", Quantity = 1 }) };
        var stack = new[] { new ExpeditionRow(cell, "New", new RitualItem { Slot = "A1", Name = "New", Quantity = 2 }) };
        var wait = new RitualReroll(old);
        Check(!wait.Ready(old) && !wait.Ready(old) && !wait.Ready(null) && !wait.Ready(new ExpeditionRow[0]),
            "Repeated old board, closed panel or empty transition");
        Check(!wait.Ready(next) && !wait.Ready(null) && !wait.Ready(next) && !wait.Ready(old) &&
            !wait.Ready(next) && !wait.Ready(stack) && wait.Ready(stack), "Stable reroll with equal item counts");
    }

    private static void ReplayReroll(string before, string after)
    {
        using (var original = new Bitmap(before))
        using (var rolled = new Bitmap(after))
        {
            var first = RitualGrid.Find(original);
            var last = RitualGrid.Find(rolled);
            Check(RitualGrid.FindVendorAsync(original).Result == null &&
                RitualGrid.FindVendorAsync(rolled).Result == null, "Ritual mistaken for a vendor");
            Check(first != null && first.RerollAvailable && last != null && !last.RerollAvailable,
                "Could not distinguish available and spent reroll buttons");
            var wait = new RitualReroll(RitualItem.Read(original, first));
            Check(!wait.Ready(RitualItem.Read(original, first)) && !wait.Ready(null) &&
                !wait.Ready(RitualItem.Read(rolled, last)) && wait.Ready(RitualItem.Read(rolled, last)),
                "Reroll transition");
            Console.WriteLine("Reroll replay passed from {0} rewards to {1} with grey dice", first.Items.Length, last.Items.Length);
        }
    }

    private static void FavoursScreenshot(Bitmap source, Bitmap rolled)
    {
        string[] slots = { "A1", "C1", "A3", "A4", "A6", "A8", "B8", "A9", "A10" };
        string[] names = { "The Vile Knight", "Shiversting", "Soul Tether", "Rondel de Ezo",
            "Nocturne", "Omen of Amelioration", "Deathrattle", "Omen of the Ancients", "Omen of Refreshment" };
        var spent = RitualGrid.Find(rolled);
        Check(spent != null && !spent.RerollAvailable, "Expected spent dice");
        foreach (var size in new[] { new Size(3262,1360), new Size(1280,720), new Size(1366,768),
            new Size(1440,900), new Size(1920,1080), new Size(2560,1440), new Size(3440,1440),
            new Size(5120,1440), new Size(3840,2160) })
        using (var screen = new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb))
        {
            double scale = size.Height / 1360.0;
            int left = Math.Max(0, size.Width / 2 - (int)Math.Round(1052 * scale));
            int top = (int)Math.Round(145 * scale);
            using (var g = Graphics.FromImage(screen))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                if (scale == 1) g.DrawImageUnscaled(source, left, top);
                else g.DrawImage(source, new Rectangle(left, top, (int)Math.Round(source.Width * scale),
                    (int)Math.Round(source.Height * scale)));
            }
            var board = RitualGrid.Find(screen);
            Check(board != null && RitualReroll.OnButton(board, new Point(left + (int)(330 * scale),
                top + (int)(130 * scale))), "Missing Ritual or active dice at " + size);
            var rows = RitualItem.Read(screen, board);
            Check(rows.Select(r=>r.Ritual.Slot).SequenceEqual(slots), "Wrong Ritual footprints at " + size +
                " " + String.Join(", ", rows.Select(r=>r.Ritual.Slot + " " + r.Text)));
            for (int i = 0; i < names.Length; i++)
                Check(!rows[i].Ritual.Verify && rows[i].Text == names[i] && rows[i].Ritual.Quantity == 1,
                    "Unexpected match at " + size + " " + slots[i] + " " + rows[i].Text);
            var pending = rows.Select(ExpeditionPricing.Parse).ToArray();
            foreach (var item in pending) item.Lookup = "Checking";
            Rectangle preview;
            using (var overlay = RitualOverlay.Render(size, board.Bounds, pending, 5m, out preview))
                Check(preview.Contains(board.Bounds) && pending.All(r=>r.Checking && !r.Total.HasValue && !r.Best),
                    "Ritual preview should identify items before pricing at " + size);
            var pricing = new ExpeditionPricing("Test", rows);
            var stamp = MarketStamp.Read(new NameValueCollection {{"Age","0"}}, DateTime.UtcNow);
            foreach (string name in names) pricing.Add(name, name == "Shiversting" ? 7m : 1m, "Test", stamp);
            var results = pricing.Evaluate();
            Check(results.Single(r=>r.Best).Row.Ritual.Slot == "C1" &&
                results.All(r=>!r.NeedsListings && r.Total.HasValue != r.Row.Ritual.Verify), "Ritual pricing at " + size);
            Rectangle area;
            using (var overlay = RitualOverlay.Render(size, board.Bounds, results, 5m, out area))
                Check(area.Contains(board.Bounds) && new Rectangle(Point.Empty,size).Contains(area),
                    "Ritual badges outside game at " + size);
            Console.WriteLine("{0}x{1}   {2}/9 confirmed", size.Width, size.Height, results.Count(r=>r.Total.HasValue));
            if (scale != 1) continue;
            Check(board.Bounds.Right > size.Height * 11 / 10 + 20, "Replay must extend beyond the old crop");
            var wait = new RitualReroll(rows);
            using (var g = Graphics.FromImage(screen))
            {
                g.Clear(Color.Black);
                g.DrawImageUnscaled(rolled, board.Bounds.Left - spent.Bounds.Left, board.Bounds.Top - spent.Bounds.Top);
            }
            var last = RitualGrid.Find(screen);
            Check(last != null && !last.RerollAvailable && !wait.Ready(rows) &&
                !wait.Ready(RitualItem.Read(screen,last)) && wait.Ready(RitualItem.Read(screen,last)),
                "Ultrawide reroll did not settle on new rewards");
        }
    }

    private static void Screenshot(Bitmap source, string[] expected)
    {
        var board = RitualGrid.Find(source);
        Check(StashGrid.Find(source)==null, "Ritual mistaken for stash");
        Check(board != null, "No ritual grid");
        var rows = RitualItem.Read(source,board);
        foreach (var row in rows)
            Console.WriteLine("{0}  {1} x {2}", row.Ritual.Slot, row.Ritual.Quantity, row.Ritual.Name);
        if (expected.Length == 0) return;
        Check(rows.Select(r=>r.Ritual.Name).SequenceEqual(expected), "Unexpected reward labels");
        Check(rows.All(r=>!r.Ritual.Verify && r.Ritual.Quantity == 1), "Unexpected quantity");
        Check(rows.Select(r=>r.Ritual.Slot).Distinct().Count()==rows.Length, "Two items at one position");
        int captureWidth = source.Height * 11 / 10 + 20;
        if (source.Width > captureWidth && board.Bounds.Right <= captureWidth)
        {
            using (var capture = source.Clone(new Rectangle(0,0,captureWidth,source.Height),PixelFormat.Format24bppRgb))
            {
                var clipped = RitualGrid.Find(capture);
                Check(clipped != null && clipped.Bounds == board.Bounds, "Game capture changed the board geometry");
                var liveRows = RitualItem.Read(capture,clipped);
                Check(liveRows.Select(r=>r.Ritual.Name).SequenceEqual(expected) &&
                    liveRows.All(r=>!r.Ritual.Verify && r.Ritual.Quantity == 1), "Game capture changed the rewards");
                Console.WriteLine("F6 capture area   {0}/{0} confirmed", rows.Length);
            }
        }
        foreach (var scale in new[]{.75,1.0,1.25})
        {
            int w=(int)(source.Width*scale), h=(int)(source.Height*scale);
            using (var full = new Bitmap(w*2,h*4/3,PixelFormat.Format24bppRgb))
            {
                using(var g = Graphics.FromImage(full))
                {
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.DrawImage(source,new Rectangle(13,36,w,h));
                }
                var moved=RitualGrid.Find(full);
                Check(moved!=null && moved.Items.Length==rows.Length && moved.RerollAvailable==board.RerollAvailable,
                    "Scaled grid or reroll detection");
                var recognized=RitualItem.Read(full,moved);
                for(int j=0;j<rows.Length;j++)
                    Check(recognized[j].Ritual.Verify || recognized[j].Ritual.Name==expected[j],
                        "Wrong label at "+scale+"x");
                Console.WriteLine("{0}x   {1}/{2} confirmed", scale, recognized.Count(r=>!r.Ritual.Verify), rows.Length);
            }
        }
    }

    private static void VendorChecks()
    {
        // Exercise the last cell and the rounding at the beginning of row 11.
        var bounds = new Rectangle(220, 292, 796, 729);
        Poe2ClipboardItem copy;
        Check(Poe2ClipboardItem.TryParse("Item Class: Gloves\nRarity: Rare\nSun Grip\nStocky Mitts\n--------\nItem Level: 83",
            out copy), "Rare gear clipboard");
        var point = new Point(bounds.Right-1,bounds.Bottom-1);
        var added = RitualItem.ApplyCopy(bounds, new ExpeditionResult[0], point, copy, 11);
        Check(added.Length == 1 && added[0].Ritual.Slot == "L11" && added[0].Bounds.Contains(point) &&
            added[0].Bounds.Bottom == bounds.Bottom, "Missed vendor cell in the 11th row");
        var market = new ExpeditionPricing("Test League", added);
        var stamp = MarketStamp.Read(new NameValueCollection {{"Age","0"}}, DateTime.UtcNow);
        market.Add("Stocky Mitts", 500m, "Test", stamp);
        var result = market.Evaluate().Single();
        Check(!result.Total.HasValue && !result.Best && !result.NeedsListings &&
            ExpeditionPanel.TradeLink(result,market.League) == PriceCheckPanel.MakeTradeUrl(
                "Stocky Mitts",null,"Rare",market.League), "Rare gear got base value or wrong lookup");
        var first = RitualItem.ApplyCopy(bounds, new ExpeditionResult[0],
            new Point(bounds.Left,(bounds.Height * 10 + 5) / 11 + bounds.Top), copy, 11);
        Check(first[0].Ritual.Slot == "A11", "Rounded vendor row seam");
    }

    private static void VendorScreenshot(Bitmap source)
    {
        string[] slots = { "A1", "C1", "C3", "A5", "C5", "A8", "A11" };
        string[] names = { "Shyaba", "Facebreaker", "Lochtonial Caress", "Necromantle",
            "Legionstride", "Apron of Emiran", "Valako's Roar" };
        foreach (double scale in new[] { 1, .50, .56, .60, .625, .667, .70, .72, .75,
            .80, .90, 1.1, 1.2, 1.25, 1.333, 1.50, 1.75 })
        {
            int x = scale == 1 ? 0 : 23, y = scale == 1 ? 0 : 51;
            int w = (int)Math.Round(source.Width * scale), h = (int)Math.Round(source.Height * scale);
            using (var frame = new Bitmap(w+x, h+y, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(frame))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    if (scale == 1) g.DrawImageUnscaled(source,0,0);
                    else g.DrawImage(source,new Rectangle(x,y,w,h));
                }
                Check(RitualGrid.Find(frame) == null && StashGrid.FindAnyAsync(frame).Result == null,
                    "Another F6 panel took priority over vendor at " + scale);
                var board = RitualGrid.FindVendorAsync(frame).Result;
                Check(board != null && board.IsVendor && board.RowCount == 11 && !board.RerollAvailable,
                    "Vendor detection at " + scale);
                var rows = RitualItem.Read(frame,board);
                Check(rows.Select(r => r.Ritual.Slot).SequenceEqual(slots) &&
                    rows.Select(r => r.Text).SequenceEqual(names) &&
                    rows.All(r => !r.Ritual.Verify && r.Ritual.Quantity == 1) &&
                    rows.Last().Ritual.Fallback()=="UniqueCharms",
                    "Vendor items at " + scale + " " + String.Join(", ",rows.Select(r=>r.Ritual.Slot+" "+r.Text)));
                if (scale != 1) continue;
                var prices = new ExpeditionPricing("Test League",rows);
                var stamp = MarketStamp.Read(new NameValueCollection {{"Age","0"}}, DateTime.UtcNow);
                foreach (var name in names)
                    prices.Add(name, name == names[1] ? 10m : 1m, "Offline", stamp);
                var results = prices.Evaluate();
                Check(results.Single(r=>r.Best).Name == names[1] && results.All(r=>r.Total>0 && !r.NeedsListings),
                    "Vendor price ranking or unwanted gem lookup");
                Check(ExpeditionPanel.TradeLink(results[1],prices.League) ==
                    PriceCheckPanel.MakeTradeUrl("Stocky Mitts","Facebreaker","Unique",prices.League), "Unique trade link");
                Rectangle bounds;
                using (var overlay=RitualOverlay.Render(source.Size,board.Bounds,results,5m,out bounds,true))
                    Check(bounds.Contains(board.Bounds) && bounds.Right > board.Bounds.Right &&
                        overlay.GetPixel(0,0).A==0, "Vendor overlay");
            }
        }
        Console.WriteLine("Vendor passed at 17 sizes. Seven matches including red gear and the row 11 charm.");
    }

    private static void ZenScreenshot(Bitmap capture)
    {
        string[] names = { "Frostbreath", "Oaksworn", "Necromantle", "Beetlebite", "Screamcatcher",
            "Enfolding Dawn", "Briarpatch", "Polcirkeln", "Valako's Roar" };
        // A centered game panel can extend beyond the original left crop.
        // Replay that case, a low title and a board entirely right of the crop.
        foreach (var test in new[] { new Rectangle(Point.Empty, capture.Size),
            new Rectangle(0,80,3262,1360), new Rectangle(525,80,3262,1360),
            new Rectangle(1580,80,3262,1360), new Rectangle(564,125,2560,1440),
            new Rectangle(40,1054,3840,2160) })
        using (var screen = new Bitmap(test.Width, test.Height, PixelFormat.Format24bppRgb))
        {
            using (var g = Graphics.FromImage(screen)) g.DrawImageUnscaled(capture, test.X, test.Y);
            int left = Math.Min(screen.Width, screen.Height * 11 / 10 + 20);
            using (var frame = screen.Clone(new Rectangle(0,0,left,screen.Height),screen.PixelFormat))
                Check(RitualGrid.Find(screen) == null && StashGrid.FindAnyAsync(frame).Result == null,
                    "Incorrect panel priority at " + test);
            var board = RitualGrid.FindVendorAsync(screen).Result;
            Check(board != null && board.IsVendor && board.Items.Length == names.Length, "Zen grid at " + test);
            var rows = RitualItem.Read(screen,board);
            Check(rows.Select(r=>r.Text).SequenceEqual(names) && rows.All(r=>!r.Ritual.Verify) &&
                rows.Last().Ritual.Slot == "C11", "Zen recognition at " + test);
            if (test.X == 0 && test.Y == 0)
            {
                var panel = VendorSearchDetector.FindAsync(screen).Result;
                Check(panel != null && panel.GridRows==11 && panel.SearchField.Contains(650,1025),
                    "Vendor search field near the Zen shop");
            }
            var pending = rows.Select(ExpeditionPricing.Parse).ToArray();
            foreach(var item in pending) item.Lookup = "Checking";
            Rectangle preview;
            using (var overlay=RitualOverlay.Render(screen.Size,board.Bounds,pending,5m,out preview,true))
                Check(preview.Contains(board.Bounds) && pending.All(r=>!r.Best && !r.Total.HasValue),
                    "Interim vendor prices must not invent values");
            var pricing = new ExpeditionPricing("Test",rows);
            var stamp = MarketStamp.Read(new NameValueCollection {{"Age","0"}}, DateTime.UtcNow);
            foreach(string name in names) pricing.Add(name, name == "Enfolding Dawn" ? 2m : 1m,"Test",stamp);
            var results = pricing.Evaluate();
            Check(results.Single(r=>r.Best).Row.Ritual.Slot=="A7" && results.All(r=>!r.NeedsListings),
                "Wrong Zen comparison");
            Rectangle final;
            using (var overlay=RitualOverlay.Render(screen.Size,board.Bounds,results,5m,out final,true))
                Check(final.Contains(board.Bounds) && new Rectangle(Point.Empty,screen.Size).Contains(final),
                    "Zen badges outside the game");
        }
        Console.WriteLine("Moment of Zen passed at six placements including 3262 x 1360 and a low panel.");
    }

    private static void GroundChecks()
    {
        var box = new Rectangle(22,36,250,40);
        Check(GroundLoot.Parse("4x REGAL SHARD",box,1).Ritual.Quantity==4 &&
            GroundLoot.Parse("12 × Scroll of Wisdom",box,2).Ritual.Quantity==12 &&
            GroundLoot.Parse("Greater Orb of Augmentation",box,3).Ritual.Name=="Greater Orb of Augmentation" &&
            GroundLoot.Parse("Uncut Support Gem (Level 5)",box,4).Ritual.Name=="Uncut Support Gem (Level 5)",
            "Ground quantity or gem mismatch");
        foreach(string bad in new[]{"Uncut Skill Gem", "Uncut Support Gem (Level 18)", "Uncut Skill Gem (Level I8)",
            "Uncut Skill Gem (Level 1 8)", "x Regal Shard", "0x Regal Shard", "Plate Belt",
            "Uncut Skill Gem (Level 20) near player", "1540 Gold", "Freebooter Cap (Tier 4)"})
            Check(GroundLoot.Parse(bad,box,1)==null,"Incorrect value assigned to "+bad);
        var slots=new[]{box,new Rectangle(25,88,300,40),new Rectangle(30,220,300,32)};
        using (var frame=new Bitmap(1280,720))
        {
            var loot=GroundLoot.FromLabels(frame,slots,new[]{"4x Regal Shard","Regal Shard","2x Scroll of Wisdom"});
            var prices=new ExpeditionPricing("Test",loot.Items);
            var stamp=MarketStamp.Read(new NameValueCollection { { "Age","0" } },DateTime.UtcNow);
            prices.Add("Regal Shard",.1m,"Test",stamp);
            prices.Add("Scroll of Wisdom",500m,"Test",stamp.FailedRefresh());
            var values=prices.Evaluate();
            var current=new StashValue(values);
            Check(current.Total==.5m && current.Stale==1 && values[0].Best,"Ground duplicates or stale price");
            Rectangle region;
            using (var image=GroundOverlay.Render(frame.Size,loot,values,out region))
                Check(new Rectangle(Point.Empty,frame.Size).Contains(region),"Ground overlay outside client");
            Check(GroundLoot.FromLabels(frame,slots,new[]{"Go to camp","Chest","4x Foo"})==null,"UI text mistaken for loot");
        }
    }

    private static void GroundScreenshot(Bitmap source)
    {
        string[] expected={"Regal Shard","Orb of Augmentation","Scroll of Wisdom","Uncut Support Gem (Level 5)","Uncut Skill Gem (Level 18)"};
        int[] quantities={4,1,4,1,1};
        foreach(double scale in new[]{1.0,.75,1.25})
        {
            int w=(int)(scale*source.Width),h=(int)(scale*source.Height);
            using (var frame=new Bitmap(w+286,h+72,PixelFormat.Format24bppRgb))
            {
                using (var g=Graphics.FromImage(frame))
                {
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    g.DrawImage(source,new Rectangle(178,25,w,h));
                }
                using(var panel=frame.Clone(new Rectangle(0,0,Math.Min(frame.Width,frame.Height*11/10+20),frame.Height),frame.PixelFormat))
                    Check(RitualGrid.Find(panel)==null && RitualGrid.FindVendorAsync(panel).Result == null && StashGrid.Find(panel)==null &&
                        ExpeditionReader.ReadAsync(panel).GetAwaiter().GetResult().Length==0,"F6 chose a different panel");
                var loot=GroundLoot.ReadAsync(frame,System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                Check(loot!=null,"No ground labels at "+scale);
                Console.WriteLine("{0}x   {1}/5 ground stacks, {2} gold, {3} inspection markers",scale,loot.Items.Length,loot.Gold,loot.Inspect.Length);
                Check(loot.Items.Length==5 && loot.Items.Select(r=>r.Ritual.Name).SequenceEqual(expected) &&
                    loot.Items.Select(r=>r.Ritual.Quantity).SequenceEqual(quantities),"Ground labels or counts at "+scale);
                if(scale==1)
                    Check(loot.Gold==1540 && loot.Inspect.Any(t=>t.Tier==4 && t.Name=="Freebooter Cap"),"Gold or tier mismatch");
                using(var patch=frame.Clone(loot.Anchor,frame.PixelFormat))
                using(var moved=new Bitmap(loot.Anchor.Width,loot.Anchor.Height))
                    Check(loot.StillVisible(patch) && !loot.StillVisible(moved),"Ground label movement");
            }
        }
    }

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            Check(RitualIcons.Count > 1000, "Missing icon index");
            Pricing();
            ManualRitualCheck();
            RitualGroupingTest.Run();
            RitualVisibilityTest.Run();
            RitualCopyTest.Run();
            RerollChecks();
            StashChecks();
            StashMarketTest.Run();
            SpecialStashTest.Run();
            GroundChecks();
            VendorChecks();
            using (var empty = new Bitmap(1280,720))
                Check(RitualGrid.Find(empty)==null,"False detection");
            if (args.Length == 2 && args[0] == "--ritual-hover")
            {
                RitualGroupingTest.Replay(args[1]);
                RitualCopyTest.Replay(args[1]);
            }
            else if (args.Length == 3 && args[0] == "--favours")
            {
                using (var source = new Bitmap(args[1]))
                using (var rolled = new Bitmap(args[2])) FavoursScreenshot(source,rolled);
            }
            else if (args.Length == 2 && args[0] == "--zen")
            {
                using (var source = new Bitmap(args[1])) ZenScreenshot(source);
            }
            else if (args.Length == 2 && args[0] == "--vendor")
            {
                using (var source = new Bitmap(args[1])) VendorScreenshot(source);
            }
            else if (args.Length > 0 && (args[0] == "--storage" || args[0] == "--augments"))
                SpecialStashTest.Replay(args.Skip(1).ToArray(), args[0] == "--augments");
            else if (args.Length > 0 && args[0] == "--tabs")
            {
                Check(args.Length==4, "Usage: --tabs currency.png essence.png gems.png");
                using (var currency = new Bitmap(args[1]))
                using (var essence = new Bitmap(args[2]))
                using (var gems = new Bitmap(args[3]))
                {
                    TabScreenshot(currency,"Currency",essence);
                    TabScreenshot(essence,"Essence",gems);
                    TabScreenshot(gems,"Gem",currency);
                }
            }
            else if (args.Length == 2 && args[0] == "--ground")
            {
                using(var source = new Bitmap(args[1])) GroundScreenshot(source);
            }
            else if (args.Length == 2 && args[0] == "--stash")
            {
                using(var source = new Bitmap(args[1])) StashScreenshot(source);
            }
            else if (args.Length == 3 && args[0] == "--reroll")
                ReplayReroll(args[1], args[2]);
            else if (args.Length > 0)
                using (var source = new Bitmap(args[0]))
                    Screenshot(source,args.Skip(1).ToArray());
            Console.WriteLine("PASS");
            return 0;
        }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
