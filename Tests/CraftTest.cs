using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class CraftTest
{
    private static void Require(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException(detail);
    }

    private static void CheckPaste()
    {
        const string copy = "Item Class: One Hand Swords\r\nRarity: Rare\r\nAzure Thorn\r\nShortsword\r\n--------\r\n" +
            "Item Level: 82\r\n--------\r\n175% increased Physical Damage";
        using (var desk = new DeskWindow(ShopSettings.CreateDefault(), delegate { return true; }))
        using (var editor = new TextBox())
        using (var combo = new ComboBox())
        using (var numeric = new NumericUpDown())
        {
            var page = (TabPage)desk.Craft.Parent;
            Require(((TabControl)page.Parent).TabPages[(int)DeskTab.Craft] == page &&
                page.Text == "Master Crafter", "Crafting must have its own tab");
            Require(!DeskWindow.ItemPasteAllowed(editor) && !DeskWindow.ItemPasteAllowed(combo)
                && !DeskWindow.ItemPasteAllowed(numeric), "Preserve editable fields");
            editor.ReadOnly = true;
            Require(DeskWindow.ItemPasteAllowed(editor) && DeskWindow.ItemPasteAllowed(page), "Allow item paste in preview");
            var panel = desk.Craft;
            panel.PasteText(copy + "\r\nNote: ~price 2 divine");
            Require(panel.CanOpen && panel.PlannerText == copy, "Clean native paste, exclude personal note");
            panel.PasteText("unrelated clipboard value");
            Require(panel.PlannerText == null, "Invalid paste retained prior item");
            foreach (var flag in new[] { "Corrupted", "Mirrored", "Unmodifiable", "Sanctified" })
            {
                panel.PasteText(copy + "\r\n" + flag);
                Require(panel.CanOpen && panel.PlannerText.Contains(flag), "Missing target template " + flag);
            }
            panel.PasteText(copy + "\r\nUnidentified");
            Require(!panel.CanOpen && panel.PlannerText == null, "Unidentified target");
            panel.PasteText(copy + "\r\nFractured");
            Require(panel.CanOpen && panel.PlannerText.Contains("Fractured"), "Fracture was lost");
            panel.PasteText(copy.Replace("Rare", "Unique"));
            Require(!panel.CanOpen && panel.PlannerText == null, "Unique leaked into planner");
            string temp = Path.Combine(Path.GetTempPath(), "Poe2OverlayCraft-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            string handoffFile = Path.Combine(temp, CraftHandoff.FileName);
            try
            {
                panel.PasteText(copy);
                var handoff = new CraftHandoff(temp);
                panel.ConnectHandoff(handoff);
                panel.PasteText(copy.Replace("175%", "170%") + "\r\nNote: ~price 2 divine");
                string data = File.ReadAllText(handoffFile);
                Require(data.Contains("170% increased Physical Damage") && !data.Contains("~price"), "Roll handoff excludes trade notes");
                Require(panel.PlannerText == copy, "Roll paste changed the target");
                panel.PasteText("not an item");
                Require(panel.PlannerText == copy && data == File.ReadAllText(handoffFile), "Invalid paste changed the roll");
                panel.PasteText(copy.Replace("175%", "171%"), true);
                Require(handoff.Session == null && !File.ReadAllText(handoffFile).Contains("170%"), "Old handoff retained a roll");
            }
            finally
            {
                File.Delete(handoffFile);
                Directory.Delete(temp);
            }
        }
        Console.WriteLine("Native craft paste, tab and editor checks passed.");
    }

    [STAThread]
    private static void Main(string[] args)
    {
        CheckPaste();
        CraftMarketCases.Run();
        const string attempt = "League </script><b>unsafe</b>";
        string html = CraftDashboard.Render(attempt, null, null);
        Require(!html.Contains(attempt) && html.Contains("\\u003c"), "Unsafe snapshot encoding");
        Require(html.Contains("One Hand Swords") && html.Contains("const Crafter =") &&
            html.Contains("const CraftImport =") && html.Contains("const CraftGuide =") &&
            html.Contains("const CraftBlockers =") && html.Contains("const DoubleExalt =") &&
            html.Contains("const CraftProgress =") && html.Contains("const CraftRecovery =") &&
            html.Contains("const CraftStarters =") && html.Contains("const CraftArt =") &&
            html.Contains("const CraftCurrencyIcons =") && html.Contains("CurrencyUpgradeToMagic.png") &&
            html.Contains("img-src data: https://web.poecdn.com/gen/image/;") &&
            html.Contains("const CraftSearch =") && html.Contains("const CraftHandoff =") &&
            html.Contains("const CraftTimeline =") && html.Contains("craftCombo") &&
            html.Contains("const GloveWorkshop =") && html.Contains("const AmuletWorkshop =") &&
            html.Contains("const CraftCycle =") && !html.Contains("/*WORKSHOP*/") &&
            html.Contains("function renderPlan()"), "Incomplete embedded dashboard");
        Require(!html.Contains("/*DATA*/") && !html.Contains("/*STYLE*/") && !html.Contains("/*SNAPSHOT*/"), "Unexpanded placeholders");
        var stub = new CraftMarket(attempt);
        const string copied = "Rarity: Rare\r\nSword\r\n--------\r\nItem Level: 82\r\n</script><b>unsafe</b>";
        var preview = CraftDashboard.Render("", stub, null, copied);
        int start = preview.IndexOf("<script id=\"snapshot\"", StringComparison.Ordinal);
        start = preview.IndexOf('>', start) + 1;
        int end = preview.IndexOf("</script>", start, StringComparison.Ordinal);
        var json = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(preview.Substring(start, end-start));
        Require((string)json["league"] == attempt && json["quotes"] != null, "Snapshot round trip");
        Require((string)json["item"] == copied && !preview.Contains(copied), "Embedded item escaping");
        Console.WriteLine("Craft market and embedded dashboard checks passed.");
        if (args.Length == 1 && (args[0] == "--preview" || args[0] == "--market"))
        {
            CraftMarket market = null;
            Dictionary<string, Dictionary<string,CraftBaseBand>> bases = null;
            if (args[0] == "--market")
            {
                using (var cancel = new CancellationTokenSource(20000))
                {
                    market = CraftMarket.LoadAsync("", new ScoutMarket(), new PriceFavoritesMarket(), cancel.Token).GetAwaiter().GetResult();
                    bases = new BasePriceMarket().CraftBasesAsync(market.League, cancel.Token).GetAwaiter().GetResult();
                    Console.WriteLine("{0} · {1} fresh currencies · {2} Normal bases", market.League,
                        market.Quotes.Values.Count(q => q.Fresh), bases.Count);
                }
            }
            Directory.CreateDirectory("dist");
            File.WriteAllText(@"dist\MasterCrafter.html", CraftDashboard.Render("", market, bases), new UTF8Encoding(false));
        }
    }
}
