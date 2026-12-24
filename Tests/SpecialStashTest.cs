using System;
using System.Collections.Specialized;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;

internal static class SpecialStashTest
{
    private static readonly string[] Kinds = { "Currency", "Delirium", "Catalysts", "Abyss", "Omens" };
    private static readonly int[] Counts = { 51, 29, 29, 21, 33 };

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
            StashReader.NameAt(8,"Omens") == "Omen of Greater Exaltation", "Fixed tiers or page order");
        Geometry();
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
    }

    // Optional private captures. Check complete slot identities, quantities,
    // rendering and tab dismissal against each native scan at other UI sizes.
    internal static void Replay(string[] paths)
    {
        Check(paths.Length == Kinds.Length, "Expected Currency, Delirium, Catalysts, Abyss and Omens captures");
        for (int i=0; i<paths.Length; i++)
        using (var source = new Bitmap(paths[i]))
        using (var other = new Bitmap(paths[(i+1)%paths.Length]))
        {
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
                    Check(rows.Length>0 && rows.All(r=>!r.Ritual.Verify && r.Ritual.Quantity>0), label+" uncertain stacks");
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
