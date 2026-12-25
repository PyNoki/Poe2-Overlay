using System;
using System.Collections.Specialized;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;

internal static class SpecialStashTest
{
    private static readonly string[] Kinds = {
        "Currency", "Delirium", "Catalysts", "Abyss", "Omens", "Idols", "Soul Cores", "Kalguuran Runes"
    };
    private static readonly int[] Counts = { 51, 29, 29, 21, 33, 32, 48, 61 };

    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException("Storage. " + message);
    }

    internal static void Run()
    {
        for (int i = 1; i < Kinds.Length; i++)
        {
            string kind = Kinds[i];
            Check(SpecialStashCatalog.Count(kind) == Counts[i], kind + " slot count");
            Check(Enumerable.Range(0, Counts[i]).Select(j => StashReader.NameAt(j, kind)).Distinct().Count() ==
                Counts[i], kind + " duplicate slot name");
            for (int j = 0; j < Counts[i]; j++)
            {
                string name = StashReader.NameAt(j, kind);
                var row = GroundLoot.Parse(name, Rectangle.Empty, 1);
                Check(row != null && row.Ritual.Name == name &&
                    row.Ritual.Category == SpecialStashCatalog.CategoryAt(j, kind), kind + " missing commodity " + name);
            }
        }
        Check(StashReader.NameAt(3,"Delirium") == "Diluted Liquid Ire" &&
            StashReader.NameAt(13,"Delirium") == "Ancient Diluted Liquid Ire" &&
            StashReader.NameAt(4,"Catalysts") == "Neural Catalyst" &&
            StashReader.NameAt(17,"Catalysts") == "Refined Neural Catalyst" &&
            StashReader.NameAt(8,"Omens") == "Omen of Greater Exaltation" &&
            StashReader.NameAt(8,"Idols") == "Stag Idol" &&
            StashReader.NameAt(28,"Idols") == "Idol of Silk" &&
            StashReader.NameAt(15,"Soul Cores") == "Soul Core of Vizoma" &&
            StashReader.NameAt(47,"Soul Cores") == "Atziri's Soul Core of Inoculation" &&
            StashReader.NameAt(15,"Kalguuran Runes") == "Warding Rune of Bodyguards" &&
            StashReader.NameAt(35,"Kalguuran Runes") == "Rune of Liberation", "Fixed tiers or page order");
        Geometry();
        AugmentGeometry();
        VerifyCopy();
        Console.WriteLine("PASS  Storage frames, fixed tiers, empty slots, copy verification and market feeds.");
    }

    private static void Geometry()
    {
        using (var frame = new Bitmap(1440,1200))
        using (var g = Graphics.FromImage(frame))
        using (var rim = new Pen(Color.FromArgb(135,120,87)))
        {
            g.Clear(Color.FromArgb(29,28,34));
            for (int y=150; y<1040; y+=76)
            for (int x=112; x<1100; x+=76)
                g.DrawRectangle(rim,x+1,y+1,68,68);
            Check(ExtraStashGrid.Find(frame)==null, "Uniform inventory mistaken for a dedicated stash");
        }
        using (var image = new Bitmap(1150, 1060, PixelFormat.Format24bppRgb))
        using (var g = Graphics.FromImage(image))
        using (var rim = new Pen(Color.FromArgb(140, 126, 106), 1))
        {
            // A matching bottom row by itself must not classify an unrelated tab.
            g.TranslateTransform(107, 48);
            g.Clear(Color.Black);
            Action<int, int[]> row = (y, columns) => {
                foreach (int x in columns)
                {
                    g.DrawRectangle(rim, x-35, y-36, 70, 71);
                    g.FillRectangle(Brushes.MidnightBlue, x-7, y-7, 14, 14);
                }
            };
            row(819, new[]{106,189,273,356,439,523,606,689});
            Check(ExtraStashGrid.Find(image) == null, "Single row mistaken for a stash");
            foreach (int y in new[]{235,361,694}) row(y, new[]{397});
            foreach (int y in new[]{445,611}) row(y, new[]{314,397,480});
            row(528, new[]{273,356,439,522});
            var grid = ExtraStashGrid.Find(image);
            Check(grid != null && grid.Kind == "Abyss" && grid.Cells.Length == 21 &&
                grid.Cells[3].Contains(504,493) && grid.Cells[10].Contains(504,659), "Translated Abyss");
            var unknown = StashReader.Read(image, grid);
            Check(unknown.Length == 21 && unknown.All(r => r.Ritual.Verify),
                "Unidentified artwork was priced by position alone");
            var cell = new Rectangle(0,0,76,76);
            g.ResetTransform();
            g.FillRectangle(Brushes.Black, cell);
            g.FillRectangle(Brushes.DarkSlateGray, 32,32,5,5);
            g.FillRectangle(Brushes.White, 0,0,16,16);
            Check(StashStack.Read(image, cell, true, 76, true) == 0, "Omen group ornament counted as a stack");
        }
    }

    private static void AugmentGeometry()
    {
        using (var frame = new Bitmap(1240,1140))
        using (var g = Graphics.FromImage(frame))
        using (var bronze = new SolidBrush(Color.FromArgb(140,126,106)))
        using (var rim = new Pen(bronze, 2))
        {
            // An inventory grid can mimic the long rows on a small UI.
            for (int y=22; y<1040; y+=85)
            for (int x=92; x<1110; x+=85)
                g.DrawRectangle(rim,x,y,72,72);
            using (var small = new Bitmap(620,570,PixelFormat.Format24bppRgb))
            using (var scaled = Graphics.FromImage(small))
            {
                scaled.InterpolationMode = InterpolationMode.HighQualityBicubic;
                scaled.PixelOffsetMode = PixelOffsetMode.Half;
                scaled.DrawImage(frame,new Rectangle(Point.Empty,small.Size));
                Check(ExtraStashGrid.Find(small)==null,"Downscaled inventory mistaken for fixed storage");
            }

            // Draw offset rows with dim, unoccupied placeholders. Check every
            // projected cell, especially the split rows and short final groups.
            Action<string, int[][]> page = (kind, rows) => {
                g.Clear(Color.Black);
                var centers = new System.Collections.Generic.List<Point>();
                foreach (var row in rows)
                for (int j=0; j<row[2]; j++)
                {
                    int x = row[0]+85*j+107, y = row[1]+58;
                    centers.Add(new Point(x,y));
                    // A Runeshape list can line up with all 32 Idols slots.
                    // Simulate every horizontal rim plus isolated patches
                    // or broad stripes of bronze, without actual side edges.
                    g.DrawLine(rim,x-35,y-36,x+35,y-36);
                    g.DrawLine(rim,x-35,y+35,x+35,y+35);
                    foreach (int side in new[]{x-35,x+35})
                        if (j%2==0)
                            foreach (int dy in new[]{-14,0,14}) g.DrawLine(rim,side-2,y+dy,side+2,y+dy);
                        else
                            g.FillRectangle(bronze,side-11,y-23,23,46);
                }
                Check(ExtraStashGrid.Find(frame)==null,kind+" detected on unframed bronze patches");
                g.Clear(Color.Black);
                foreach (Point center in centers)
                {
                    int x = center.X, y = center.Y;
                    g.DrawRectangle(rim,x-35,y-36,70,71);
                    g.FillRectangle(Brushes.DarkSlateGray,x-7,y-7,14,14);
                }
                var grid = ExtraStashGrid.Find(frame);
                Check(grid!=null && grid.Kind==kind && grid.Cells.Length==centers.Count &&
                    grid.Cells.Select((cell,i)=>cell.Contains(centers[i])).All(v=>v),kind+" slot positions");
                Check(StashReader.Read(frame,grid).Length==0,kind+" phantom stacks");
            };
            page("Idols",new[] { new[]{112,196,8},new[]{154,298,7},new[]{154,443,7},
                new[]{154,587,7},new[]{324,732,3} });
            page("Soul Cores",new[] { new[]{96,145,8},new[]{96,230,8},new[]{96,341,8},
                new[]{138,426,7},new[]{138,537,7},new[]{181,622,6},new[]{266,732,4} });
            page("Kalguuran Runes",new[] { new[]{63,71,9},new[]{63,156,6},new[]{616,156,2},
                new[]{63,250,9},new[]{63,335,7},new[]{63,420,9},new[]{63,505,4},
                new[]{148,598,7},new[]{63,684,7},new[]{743,684,1} });
        }
    }

    private static void VerifyCopy()
    {
        var grid = new StashGrid { Kind = "Abyss", Cells = new Rectangle[21] };
        var slot = grid.Cells[10] = new Rectangle(100,100,76,76);
        var unknown = new ExpeditionRow(slot, "", new RitualItem { Slot="A11", Name="Check item", Verify=true });
        var scan = new ExpeditionPricing("Example", new[] { unknown }).Evaluate();
        string expected = StashReader.ExpectedCopyName(grid, scan, slot);
        Check(expected == "Preserved Rib", "Incorrect fixed item for an uncertain slot");
        Poe2ClipboardItem copy;
        const string header = "Item Class: Stackable Currency\nRarity: Currency\n";
        const string count = "\n--------\nStack Size: 12/20";
        Check(Poe2ClipboardItem.TryParse(header+expected+"\n--------\nStack Size: ?/20", out copy) &&
            StashReader.ApplyCopy(grid, scan, slot.Location, copy) == null, "Unreadable quantity became one");
        Check(Poe2ClipboardItem.TryParse(header+"Gnawed Rib"+count, out copy) &&
            StashReader.StackCopyProblem(expected, copy) != null &&
            StashReader.ApplyCopy(grid, scan, slot.Location, copy) == null, "Wrong tier accepted");
        Check(Poe2ClipboardItem.TryParse(header+expected+count, out copy) &&
            StashReader.StackCopyProblem(expected, copy) == null, "Correct tier rejected");
        var replaced = StashReader.ApplyCopy(grid, scan, slot.Location, copy);
        Check(replaced != null && replaced.Length == 1 && replaced[0].Ritual.Quantity == 12 &&
            replaced[0].Ritual.Category == "abyss" && replaced[0].Ritual.Confirmed &&
            StashReader.ExpectedCopyName(grid, new ExpeditionPricing("Example", replaced).Evaluate(), slot) == null,
            "Copy duplicated a slot or lost the confirmed tier");

        // These two Ancient Runes use the same icon but have different prices.
        grid = new StashGrid { Kind="Kalguuran Runes", Cells=new Rectangle[61] };
        grid.Cells[17] = slot;
        Check(Poe2ClipboardItem.TryParse(header+"Ancient Rune of Extraction"+count,out copy) &&
            StashReader.ApplyCopy(grid,scan,slot.Location,copy)==null,"Shared icon allowed the wrong rune");
        Check(Poe2ClipboardItem.TryParse(header+"Ancient Rune of Splinters"+count,out copy) &&
            StashReader.ApplyCopy(grid,scan,slot.Location,copy).Single().Ritual.Quantity==12,
            "Correct shared-icon rune rejected");
    }

    // Optional private captures. Check complete slot identities, quantities,
    // rendering and tab dismissal against each native scan at other UI sizes.
    internal static void Replay(string[] paths, bool augments)
    {
        Check(paths.Length == (augments ? 3 : 5), augments ? "Expected Idols, Soul Cores and Kalguuran Runes captures" :
            "Expected Currency, Delirium, Catalysts, Abyss and Omens captures");
        for (int p=0; p<paths.Length; p++)
        using (var source = new Bitmap(paths[p]))
        using (var other = new Bitmap(paths[(p+1)%paths.Length]))
        {
            int i = p + (augments ? 5 : 0);
            string[] baseline = null;
            foreach (double scale in new[]{1, .72, .75, .8, .81, .94, 1.065, 1.0667, 1.25, 1.5, 1.6})
            {
                int w = (int)Math.Round(source.Width*scale), h = (int)Math.Round(source.Height*scale);
                bool native = scale == 1;
                string label = Kinds[i] + " " + scale + "x";
                using (var frame = new Bitmap(w+(native?0:208), h+(native?0:160), PixelFormat.Format24bppRgb))
                {
                    using (var g = Graphics.FromImage(frame))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        if (native) g.DrawImageUnscaled(source,0,0);
                        else g.DrawImage(source,new Rectangle(107,58,w,h));
                    }
                    Check(RitualGrid.Find(frame)==null,label+" mistaken for Ritual rewards");
                    var grid = StashGrid.FindAnyAsync(frame).GetAwaiter().GetResult();
                    Check(grid != null && grid.Kind==Kinds[i] && grid.Cells.Length==Counts[i], label+" grid");
                    var rows = StashReader.Read(frame, grid);
                    Check((augments || rows.Length>0) && rows.All(r=>!r.Ritual.Verify && r.Ritual.Quantity>0),
                        label+" uncertain stacks "+String.Join(", ",rows.Where(r=>r.Ritual.Verify).Select(r=>r.Ritual.Slot)));
                    var stacks = rows.Select(r=>r.Ritual.Slot+" "+r.Ritual.Name+" x"+r.Ritual.Quantity).ToArray();
                    if (native)
                    {
                        Console.WriteLine(label+"   "+String.Join(", ", stacks));
                        baseline = stacks;
                    }
                    Check(stacks.SequenceEqual(baseline),label+" different stacks: "+String.Join(", ",stacks));
                    var market = new ExpeditionPricing("Example", rows);
                    var stamp = MarketStamp.Read(new NameValueCollection {{"Age","0"}}, DateTime.UtcNow);
                    foreach (var item in rows) market.Add(item.Ritual.Name, 1m, "Test", stamp, 100m);
                    var result = market.Evaluate();
                    Check(new StashValue(result).Total==rows.Sum(r=>r.Ritual.Quantity),label+" subtotal");
                    Rectangle area;
                    using (var layer=StashOverlay.Render(new Size(frame.Width+1300, frame.Height),grid.Bounds,result,out area,grid))
                        RitualTest.CheckStashVisibility(frame,grid,layer,area,label,native ? other : null);
                }
            }
        }
    }
}
