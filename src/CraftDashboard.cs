using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// Local planner with optional CDN currency images. No port or local service.
internal static class CraftDashboard
{
    internal static Button LaunchButton(PriceCheckPanel price, ScoutMarket scout, PriceFavoritesMarket exchange, CraftPanel panel)
    {
        var button = CraftPanel.MakeButton("Custom craft", true);
        button.AccessibleDescription = "Open the local craft planner with a price snapshot for the Price check league.";
        var bases = new BasePriceMarket();
        var shutdown = new CancellationTokenSource();
        button.Disposed += delegate { shutdown.Cancel(); };
        button.Click += async delegate
        {
            if (!button.Enabled) return;
            string league = price.League;
            string item = panel.PlannerText;
            panel.Busy = true;
            button.Enabled = false;
            button.Text = "Pricing…";
            try
            {
                CraftMarket market = null;
                Dictionary<string, Dictionary<string, CraftBaseBand>> bands = null;
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(shutdown.Token))
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(12));
                    try
                    {
                        market = await CraftMarket.LoadAsync(league, scout, exchange, timeout.Token);
                        bands = await bases.CraftBasesAsync(market.League, timeout.Token);
                    }
                    catch (Exception ex)
                    {
                        if (shutdown.IsCancellationRequested) return;
                        DebugLog.Error("Crafting", "Market snapshot incomplete. Manual pricing available.", ex);
                    }
                }
                if (button.IsDisposed || panel.PlannerText != item) return;
                string path = Path.Combine(AppInfo.DataDirectory, "MasterCrafter.html");
                Directory.CreateDirectory(AppInfo.DataDirectory);
                var handoff = new CraftHandoff(AppInfo.DataDirectory);
                File.WriteAllText(path, Render(league, market, bands, item, handoff.Session), new UTF8Encoding(false));
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                panel.ConnectHandoff(handoff);
            }
            catch (Exception ex)
            {
                DebugLog.Error("Crafting", "Could not open local planner.", ex);
                if (!button.IsDisposed)
                    MessageBox.Show(button.FindForm(), "Could not open Master Crafter. Check your default browser and settings folder.",
                        AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                if (!button.IsDisposed)
                {
                    panel.Busy = false;
                    panel.UpdateLaunch();
                }
            }
        };
        return button;
    }

    private static string Read(string name)
    {
        using (var stream = typeof(CraftDashboard).Assembly.GetManifestResourceStream(name))
        using (var reader = new StreamReader(stream, Encoding.UTF8))
            return reader.ReadToEnd();
    }

    internal static string Render(string league, CraftMarket market, Dictionary<string, Dictionary<string, CraftBaseBand>> bases,
        string item = null, string handoff = null)
    {
        var json = new JavaScriptSerializer { MaxJsonLength = 16000000 };
        var snapshot = new {
            item = item,
            handoff = handoff,
            league = market == null ? league : market.League,
            bases = bases ?? new Dictionary<string, Dictionary<string, CraftBaseBand>>(),
            quotes = market == null ? null : market.Quotes.ToDictionary(kv => kv.Key, kv => new {
                price = kv.Value.Exalted, source = kv.Value.Source,
                at = kv.Value.SnapshotUtc.ToString("o", CultureInfo.InvariantCulture),
                until = kv.Value.FreshUntilUtc.ToString("o", CultureInfo.InvariantCulture)
            })
        };
        // Both feeds are inert JSON. Escape the HTML parser's closing-tag sentinel.
        return Read("planner.html")
            .Replace("/*STYLE*/", Read("style.css") + "\n" + Read("search.css") + "\n" + Read("timeline.css"))
            .Replace("/*SEARCH*/", Read("search.js"))
            .Replace("/*TIMELINE*/", Read("timeline.js"))
            .Replace("/*HANDOFF*/", Read("handoff.js"))
            .Replace("/*ENGINE*/", Read("engine.js"))
            .Replace("/*GUIDE*/", Read("guide.js"))
            .Replace("/*BLOCKERS*/", Read("blockers.js"))
            .Replace("/*DOUBLE*/", Read("double.js"))
            .Replace("/*WORKSHOP*/", Read("workshop.js") + "\n" + Read("amulet.js") + "\n" + Read("cycles.js"))
            .Replace("/*STARTERS*/", Read("starters.js"))
            .Replace("/*RECOVERY*/", Read("recovery.js"))
            .Replace("/*ART*/", Read("currencyIcons.js") + "\n" + Read("art.js"))
            .Replace("/*PROGRESS*/", Read("progress.js"))
            .Replace("/*IMPORT*/", Read("import.js"))
            .Replace("/*DASHBOARD*/", Read("dashboard.js"))
            .Replace("/*DATA*/", Read("CraftData.json").Replace("<", "\\u003c"))
            .Replace("/*SNAPSHOT*/", json.Serialize(snapshot).Replace("<", "\\u003c"));
    }
}
