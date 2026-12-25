using System;
using System.Collections.Specialized;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Xml.Serialization;
using Forms = System.Windows.Forms;

// Runs without a game, network connection, clipboard or keyboard hook.
internal static class ExpeditionTest
{
    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static ExpeditionRow[] Rows(params string[] labels)
    {
        return labels.Select((text, i) => new ExpeditionRow(new Rectangle(39, 118 + 60 * i, 620, 50), text)).ToArray();
    }

    private static readonly string[] Runeshapes = {
        "Skill Level 20: Fragments Of The Past", "Skill Level 20: Eternal March",
        "Skill Level 20: Detonate Living", "Verisium Pile", "Support: Concussive Runes",
        "Skill: Conductive Runes", "Skill: Repulsion", "Skill: Frostflame Nova",
        "Skill: Fragments Of The Past", "Skill: Eternal March", "Skill: Detonate Living"
    };

    private static void CheckRuneshapes(MarketStamp fresh)
    {
        var rows = Rows(Runeshapes);
        var prices = new ExpeditionPricing("League A", rows);
        prices.Add("Uncut Skill Gem (Level 20)", 9000m, "Test", fresh);
        prices.Add("Detonate Living (Level 19)", 500m, "Test", fresh);
        prices.Add("Verisium", 100m, "Test", fresh);
        var results = prices.Evaluate();
        Check(results.All(r => !r.Total.HasValue && !r.Best), "Unrelated quotes leaked into a reward");
        Check(results[3].UnitOnly && results[3].UnitPrice == 100m && results[3].Quantity == 0 &&
            results[3].Name == "Verisium Pile", "Pile quantity must remain unknown");
        Check(results[4].GemKind == "Support" && results[5].GemKind == "Skill", "Gem kind");
        for (int i = 0; i < results.Length; i++)
        {
            var result = results[i];
            string url = ExpeditionPanel.TradeLink(result, "League A");
            Check(url.StartsWith("https://www.pathofexile.com/trade2/search/poe2/League%20A?q="), "Trade league");
            string body = Uri.UnescapeDataString(url.Substring(url.IndexOf("?q=") + 3));
            var search = new JavaScriptSerializer().Deserialize<TradeSearch>(body);
            string expected = i == 3 ? "Verisium" : Runeshapes[i].Split(':').Last().Trim();
            Check(search.query.type == expected && search.sort.price == "asc", "Trade name/sort for " + expected);
            if (i < 3)
            {
                var level = search.query.filters.misc_filters.filters.gem_level;
                Check(level.min == 20 && level.max == 20, "Gem level must be exact");
            }
            else Check(search.query.filters == null || search.query.filters.misc_filters.filters.gem_level == null,
                "Invented a level for " + expected);
        }
        prices.Add("Eternal March", 12m, "Test", fresh);
        prices.Add("Eternal March (Level 20)", 28m, "Test", fresh);
        prices.Add("Concussive Runes", 4m, "Test", fresh);
        prices.Add("Frostflame Nova", 1000m, "Test", fresh.FailedRefresh());
        results = prices.Evaluate();
        Check(results[1].Total == 28m && results[1].Best && results[9].Total == 12m &&
            results[4].Total == 4m && results[7].Stale && results.Count(r => r.Best) == 1,
            "Level, support, stale or pile comparison");
        Check(ExpeditionPricing.Expire(results, fresh.FreshUntilUtc) && results[3].Stale &&
            !results.Any(r => r.Best), "Expire unit price");
        foreach (string gem in new[] { "Conductive Runes", "Concussive Runes", "Powered by Verisium",
            "Fragments of the Past (Level 20)", "Healing Runes" })
            Check(ExpeditionPricing.ExchangeCategory(gem) == "Expedition", "Wrong category " + gem);
        foreach (string saga in new[] { "Aldur's Saga", "Medved’s Saga", "Olroth's Saga", "Uhtred's Saga", "Vorana's Saga" })
            Check(ExpeditionPricing.ExchangeCategory(saga) == "Ritual", "Wrong category " + saga);
        foreach (string rune in new[] { "Emergent Vigour", "Emergent Instinct", "Emergent Possibility", "Emergent Protection" })
            Check(ExpeditionPricing.ExchangeCategory(rune) == "Runes", "Wrong category " + rune);
        Check(ExpeditionPricing.ExchangeCategory("Perfect Flux") == "Expedition" &&
            ExpeditionPricing.ExchangeCategory("Core Destabiliser") == "Currency" &&
            ExpeditionPricing.ExchangeCategory("Runic Alloy") == "Verisium" &&
            ExpeditionPricing.ExchangeCategory("Rakiata's Flow") == "LineageSupportGems", "Category mapping");
        Check(RuneshapeCatalog.CleanLabel("Skill Level 20: Fragments Of lhe Past") == Runeshapes[0] &&
            RuneshapeCatalog.CleanLabel("Skill Level 20: Fragments Of Past") == Runeshapes[0] &&
            RuneshapeCatalog.CleanLabel("Skill Level 19: Unknown") == "Skill Level 19: Unknown", "OCR repair");
    }

    private sealed class TradeSearch
    {
        public TradeSearch query { get; set; }
        public TradeSearch sort { get; set; }
        public string type { get; set; }
        public string price { get; set; }
        public TradeSearch filters { get; set; }
        public TradeSearch misc_filters { get; set; }
        public TradeSearch gem_level { get; set; }
        public int min { get; set; }
        public int max { get; set; }
    }

    private static string Offer(string seller, string currency, decimal amount, int level = 20,
        string league = "A", bool corrupted = false, string name = "Eternal March")
    {
        return new JavaScriptSerializer().Serialize(new {
            item = new { baseType = name, league, corrupted,
                properties = new[] { new { name = "Level", values = new[] { new object[] { level + " (Max)", 0 } } } } },
            listing = new { account = new { name = seller }, price = new { currency, amount } }
        });
    }

    private static RuneshapeMarket.Reply Response(string json)
    {
        return new RuneshapeMarket.Reply { Headers = new NameValueCollection { { "Age", "0" } },
            Json = json, Status = 200 };
    }

    private static void CheckListingQueue(MarketStamp fresh)
    {
        var scan = new ExpeditionPricing("A", Rows(Runeshapes[1], Runeshapes[1], "Exalted Orb", "Skill: Unknown"));
        scan.Add("Chaos Orb", 4m, "Feed", fresh);
        scan.Add("Divine Orb", 100m, "Feed", fresh.FailedRefresh());
        string offers = "{\"result\":[" + String.Join(",", new[] {
            Offer("first","exalted",1), Offer("first","exalted",2), Offer("second","chaos",1),
            Offer("third","exalted",10), Offer("wrongLevel","exalted",1,19),
            Offer("wrongLeague","exalted",1,20,"B"), Offer("staleRate","divine",1),
            Offer("corrupt","exalted",1,20,"A",true), Offer("wrongGem","exalted",1,20,"A",false,"Skyfall")
        }) + "]}";
        int requests = 0;
        var market = new RuneshapeMarket((url, body, token) => {
            ++requests;
            if (body != null)
            {
                Check(url.EndsWith("/search/poe2/A") && body.Contains("Eternal March") &&
                    body.Contains("gem_level"), "Unexpected gem query");
                return Response("{\"id\":\"testid\",\"result\":[\"abc\",\"def\"]}");
            }
            Check(url.EndsWith("/fetch/abc,def?query=testid&realm=poe2"), "Wrong search result page");
            return Response(offers);
        });
        var results = scan.Evaluate();
        bool sawProgress = false, finished = false;
        market.CheckAsync(scan, results, message => {
            if (message == null) finished = true;
            else
            {
                if (message.Contains("1/1")) sawProgress = true;
                Check(!results.Any(r => r.Best), "Winner before queue completion");
            }
        }, CancellationToken.None).GetAwaiter().GetResult();
        Check(requests == 2 && sawProgress && finished && results[0].Total == 4m && results[0].Sellers == 3 &&
            results[1].Best && results[1].Total == 4m && !results[3].Total.HasValue, "Live estimate logic");
        var repeat = scan.Evaluate();
        market.CheckAsync(scan, repeat, delegate { }, CancellationToken.None).GetAwaiter().GetResult();
        Check(requests == 2 && repeat[0].Total == 4m && repeat[0].CheckedUtc == results[0].CheckedUtc,
            "Repeat scan repeated the query or refreshed the quote time");
        var lone = RuneshapeMarket.ReadPage("{\"result\":[" + Offer("one", "exalted", 900m) + "]}",
            scan, "Eternal March", 20, DateTime.UtcNow, fresh.FreshUntilUtc);
        lone.Apply(results[0]);
        ExpeditionPricing.Rank(results);
        Check(!results[0].Best && results[1].Best && results[0].Sellers == 1, "Single seller ranked");
        var plain = RuneshapeMarket.ReadPage(offers, scan, "Eternal March", null, DateTime.UtcNow, fresh.FreshUntilUtc);
        Check(plain.Sellers == 4 && plain.Unit == 1m, "Level-free price leaked into exact level");
        var empty = new RuneshapeMarket((url, body, token) => Response("{\"id\":\"empty\",\"result\":[]}"));
        var missing = scan.Evaluate();
        empty.CheckAsync(scan, missing, delegate { }, CancellationToken.None).GetAwaiter().GetResult();
        Check(missing[0].Lookup == "No asks" && !missing[0].Total.HasValue, "Missing listing was priced");
        var limited = new RuneshapeMarket((url, body, token) => {
            requests++;
            return new RuneshapeMarket.Reply { Status = 429, Headers = new NameValueCollection { { "Retry-After", "120" } } };
        });
        var full = new ExpeditionPricing("A", Rows(Runeshapes));
        var bulkOnly = full.Evaluate();
        bool bulkFinished = false;
        limited.CheckAsync(full, bulkOnly, status => bulkFinished = status == null,
            CancellationToken.None, false).GetAwaiter().GetResult();
        Check(requests == 2 && bulkFinished && bulkOnly.Count(r => r.Lookup == "Trade off") == 10 &&
            !bulkOnly.Any(r => r.Checking), "Bulk-only scan sent a Trade request or left the queue open");
        using (var lostFocus = new CancellationTokenSource())
        {
            try
            {
                limited.CheckAsync(full, full.Evaluate(), status => {
                    if (status != null && status.StartsWith("Searching")) lostFocus.Cancel();
                }, lostFocus.Token).GetAwaiter().GetResult();
                Check(false, "Lookup continued after focus loss");
            }
            catch (OperationCanceledException) { Check(requests == 2, "Request after losing game focus"); }
        }
        var paused = full.Evaluate();
        limited.CheckAsync(full, paused, delegate { }, CancellationToken.None).GetAwaiter().GetResult();
        Check(requests == 3 && paused.Count(r => r.Lookup == "Rate limit") == 10 &&
            !paused.Any(r => r.Best || r.Checking), "429 did not stop the batch");
        limited.CheckAsync(full, full.Evaluate(), delegate { }, CancellationToken.None).GetAwaiter().GetResult();
        Check(requests == 3, "Cooldown bypassed on rescan");
        using (var cancel = new CancellationTokenSource())
        {
            var slow = new RuneshapeMarket((url, body, token) => {
                requests++; cancel.Cancel(); return Response("{\"id\":\"cancel\",\"result\":[\"abc\"]}");
            });
            try
            {
                slow.CheckAsync(full, full.Evaluate(), delegate { }, cancel.Token).GetAwaiter().GetResult();
                Check(false, "Dismissed queue kept running");
            }
            catch (OperationCanceledException) { Check(requests == 4, "Extra requests after dismissing"); }
        }
    }

    // The attached scrolled list has a clipped top recipe, five-rune level
    // 20 rows, and a darker final three-rune row. Exercise the F6 crop too.
    private static readonly int[] Heights = { 0, 720, 768, 864, 900, 960, 1000, 1024, 1080,
        1152, 1200, 1360, 1440, 1600, 1800, 2160 };

    private static void CheckRewardImage(Bitmap original, string layout, MarketStamp fresh)
    {
        bool wrapped = layout == "--wrapped", firstPage = layout == "--runeshapes";
        // This capture has six long level-20 labels and a clipped twelfth row.
        var expected = firstPage ? new[] { "Skill Level 20: Conductive Runes", "Skill Level 20: Repulsion",
            "Skill Level 20: Frostflame Nova" }.Concat(Runeshapes.Take(8)).ToArray() : Runeshapes;
        foreach (int h in Heights)
        {
            double scale = h == 0 ? 1 : h / (firstPage ? 850.0 : 1000.0);
            int x = h == 0 ? 0 : h / 30, y = h / 9;
            using (var frame = new Bitmap(h == 0 ? original.Width : h * 11 / 10 + 20,
                h == 0 ? original.Height : h, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(frame))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(original, new Rectangle(x, y, (int)Math.Round(scale * original.Width),
                        (int)Math.Round(scale * original.Height)));
                }
                Check(RitualGrid.Find(frame) == null && RitualGrid.FindVendorAsync(frame).Result == null &&
                    StashGrid.FindAnyAsync(frame).GetAwaiter().GetResult() == null,
                    "Wrong F6 panel at " + h);
                RuneshapeVisibility page = null;
                var rows = ExpeditionReader.ReadPageAsync(frame, delegate {
                    throw new InvalidOperationException("Unnecessary second capture at " + h);
                }, CancellationToken.None, (captured, choices) => page = RuneshapeVisibility.Create(captured, choices))
                    .GetAwaiter().GetResult();
                Check(page != null, "Missing page check at " + h);
                using (var visible = frame.Clone(page.Bounds, frame.PixelFormat))
                using (var closed = new Bitmap(page.Bounds.Width, page.Bounds.Height))
                    Check(page.Matches(visible) && !page.Matches(closed), "Runeshape visibility at " + h);
                if (wrapped)
                {
                    const string name = "Hedgewitch Assandra's Rune of Wisdom";
                    var snapshot = new ExpeditionPricing("A", rows);
                    snapshot.Add(name, 2.25m, "Test", fresh);
                    var priced = snapshot.Evaluate();
                    Check(rows.Length == 1 && rows[0].Text == "1x " + name &&
                        Math.Abs(rows[0].Bounds.Bottom - y - 165 * scale) < 4 * scale &&
                        priced[0].Quantity == 1 && priced[0].Total == 2.25m && !priced[0].NeedsListings &&
                        ExpeditionPricing.ExchangeCategory(priced[0].Name) == "Runes",
                        "Wrapped reward at " + h + " " + String.Join(" | ", rows.Select(r => r.Text)));
                    continue;
                }
                Check(rows.Select(row => row.Text).SequenceEqual(expected,
                    firstPage ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal),
                    layout + " rewards at " + h + " " + String.Join(" | ", rows.Select(row => row.Text)));
                if (firstPage)
                    Check(rows.Take(6).Select(ExpeditionPricing.Parse).All(r => r.GemLevel == 20 && r.NeedsListings),
                        "Missing level-20 lookup at " + h);
                for (int i = 0; i < rows.Length; i++)
                {
                    Rectangle r = rows[i].Bounds;
                    double center = firstPage ? 97.5 + i * 37.1 : 136 + i * 44.2;
                    Check(Math.Abs(r.Right - x - (firstPage ? 476 : 489) * scale) < 6 * scale &&
                        Math.Abs(r.Top + r.Height * .5 - y - center * scale) < 4 * scale,
                        "Misaligned price at " + h + " row " + i);
                }
            }
        }
        Console.WriteLine((wrapped ? "Wrapped reward priced" : "All 11 full rewards detected") +
            " at native size and 15 scaled sizes.");
        if (wrapped) CheckRecovery(original);
    }

    private static void RewardBadges()
    {
        // Six engravings put the reward below the icons. Shorter recipes
        // put it on the same line. Both layouts can occur on one page.
        var tall = new Rectangle(58, 184, 620, 92);
        var single = new Rectangle(58, 286, 620, 50);
        var rows = new[] {
            new ExpeditionResult { Row = new ExpeditionRow(tall, "3x Greater Regal Orb"), Total = 3m },
            new ExpeditionResult { Row = new ExpeditionRow(single, "1x Greater Exalted Orb"), Total = 5m }
        };
        Rectangle frame;
        using (var layer = ExpeditionOverlay.Render(new Size(1920, 1080), rows, out frame))
        {
            int x = tall.Right + 140 - frame.X;
            Check(frame.Right >= tall.Right + 230 &&
                layer.GetPixel(x, tall.Top + 20 - frame.Y).A == 0 &&
                layer.GetPixel(x, tall.Bottom - 22 - frame.Y).A > 200 &&
                layer.GetPixel(x, single.Top + 25 - frame.Y).A > 200,
                "Runeshape price column must align with each reward label");
        }
        var narrow = new Size(700, 720);
        using (var layer = ExpeditionOverlay.Render(narrow, rows, out frame))
        {
            Check(new Rectangle(Point.Empty, narrow).Contains(frame), "Runeshape badges outside the client");
            Check(layer.GetPixel(tall.Right - 100 - frame.X, tall.Top + 24 - frame.Y).A > 200 &&
                layer.GetPixel(single.Left + 75 - frame.X, single.Top + 25 - frame.Y).A > 200,
                "Missing narrow Runeshape badges");
            foreach (var label in new[] { new Rectangle(65, 235, 600, 35), new Rectangle(220, 292, 445, 38) })
                for (int y = label.Top; y < label.Bottom; y++)
                for (int x = label.Left; x < label.Right; x++)
                    Check(layer.GetPixel(x - frame.X, y - frame.Y).A == 0, "Badge covering a reward name");
        }
    }

    private static void PageVisibility()
    {
        var rows = Rows(Runeshapes);
        using (var frame = new Bitmap(1100, 820))
        {
            using (Graphics g = Graphics.FromImage(frame))
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    Rectangle box = rows[i].Bounds;
                    g.FillRectangle(Brushes.Wheat, box);
                    // Alternate marks on repeating paper so a one-row scroll
                    // keeps all the frames in place but changes every label.
                    for (int x = box.Left + 280; x < box.Right; x += 14)
                        g.FillRectangle(Brushes.Black, x, box.Top + 16 + i % 2 * 10, 5, 6);
                }
            }
            var page = RuneshapeVisibility.Create(frame, rows);
            Check(page != null, "Missing Runeshape visibility tracker");
            using (var patch = frame.Clone(page.Bounds, frame.PixelFormat))
            {
                Check(page.Matches(patch), "Visible Runeshapes dismissed");
                using (var g = Graphics.FromImage(patch))
                    g.DrawImageUnscaled(frame, -page.Bounds.Left, -page.Bounds.Top - 60);
                Check(!page.Matches(patch), "Scrolled Runeshapes retained");
                using (var g = Graphics.FromImage(patch)) g.Clear(Color.Black);
                Check(!page.Matches(patch), "Closed Runeshapes retained");
            }
        }
    }

    // Exercise alternate rewards using the same observed layout. An obscured
    // capture may recover once, but must never trigger a loop or a fake quote.
    private static void CheckRecovery(Bitmap original)
    {
        using (var page = new Bitmap(840, 890, PixelFormat.Format24bppRgb))
        using (var obscured = new Bitmap(original))
        {
            var labels = new[] { "12x Regal Orb", "3x Perfect Flux", "Skill Level 20: Eternal March",
                "Support: Concussive Runes", "2x Saqawal's Rune of the Sky",
                "2x Exalted Orb", "5x Regal Orb", "4x Runic Alloy", "1x Perfect Flux" };
            using (var g = Graphics.FromImage(page))
            using (var font = new Font("Georgia", 17, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var paper = new SolidBrush(Color.FromArgb(203, 186, 158)))
            using (var format = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
            {
                int y = 92;
                for (int i = 0; i < labels.Length; i++)
                {
                    bool stacked = i < 5;
                    g.DrawImage(original, new Rectangle(0, y, 497, stacked ? 75 : 41), 0, 94,
                        497, stacked ? 75 : 41, GraphicsUnit.Pixel);
                    int left = stacked ? 36 : 36 + 38 * (i - 2);
                    int top = y + (stacked ? 41 : 4);
                    int height = stacked ? 29 : 37;
                    g.FillRectangle(paper, left, top, 491 - left, height);
                    g.DrawString(labels[i], font, Brushes.Black, new RectangleF(left, top, 489-left, height), format);
                    y += stacked ? 76 : 45;
                }
            }
            using (var g = Graphics.FromImage(obscured))
                g.FillRectangle(Brushes.Wheat, 36, 135, 455, 29);
            int captures = 0;
            var rows = ExpeditionReader.ReadPageAsync(obscured, delegate {
                captures++;
                return Task.FromResult(new Bitmap(page));
            }, CancellationToken.None).GetAwaiter().GetResult();
            Check(captures == 1 && rows.Select(r => r.Text).SequenceEqual(labels),
                "Did not recover distinct rewards " + String.Join(" | ", rows.Select(r => r.Text)));
            var unresolved = ExpeditionReader.ReadPageAsync(obscured, delegate {
                captures++;
                return Task.FromResult(new Bitmap(obscured));
            }, CancellationToken.None).GetAwaiter().GetResult();
            var result = new ExpeditionPricing("A", unresolved).Evaluate().Single();
            Check(captures == 2 && result.Source == "Unreadable" && !result.Total.HasValue &&
                !result.NeedsListings && !result.Best, "Unresolved text should stop safely after one recapture");
            Console.WriteLine("Recovery, varied rewards, multiple digits and persistent occlusion passed.");
        }
    }

    private static void CheckFreshness(DateTime now, MarketStamp fresh, MarketItem[] items)
    {
        var old = MarketStamp.Read(new NameValueCollection {
            { "Date", now.ToString("R") }, { "Last-Modified", now.AddMinutes(-11).ToString("R") }
        }, now);
        Check(!old.FreshAt(now), "A newly downloaded old snapshot is still stale");
        Check(!MarketStamp.Read(new NameValueCollection { { "Date", now.ToString("R") } }, now, old).FreshAt(now),
            "HTTP 304 lost the old source timestamp");
        var sameVersion = MarketStamp.Read(new NameValueCollection { { "Date", now.ToString("R") } },
            now, MarketStamp.Read(new NameValueCollection { { "Age", "0" } }, now.AddMinutes(-11)));
        Check(!sameVersion.FreshAt(now), "An unchanged feed cannot renew old data by its check time");
        Check(!MarketStamp.Read(new NameValueCollection(), now).FreshAt(now), "Age unavailable");
        Check(!MarketStamp.Read(new NameValueCollection { { "Age", "600" } }, now).FreshAt(now), "Expired proxy age");
        Check(!MarketStamp.Read(new NameValueCollection { { "Date", now.ToString("R") },
            { "CF-Cache-Status", "STALE" } }, now).FreshAt(now), "Stale cache response");
        var shortLife = MarketStamp.Read(new NameValueCollection { { "Age", "85" },
            { "Cache-Control", "public, max-age=120, stale-if-error=3600" } }, now);
        Check(shortLife.FreshAt(now.AddSeconds(34)) && !shortLife.FreshAt(now.AddSeconds(35)),
            "Earlier cache expiry or Age ignored");
        Check(fresh.FreshAt(now) && !fresh.FreshAt(now.AddMinutes(10)) &&
            !fresh.FailedRefresh().FreshAt(now), "Freshness window or failed refresh");
        var scan = new ExpeditionPricing("First",
            Rows("2x Glassblower's Bauble", "3x Regal Orb", "2x Exalted Orb", "Support: Runic Infusion"));
        scan.AddScout(items, old);
        var expired = scan.Evaluate();
        Check(expired[0].Stale && expired[0].Total == 6.2m && expired[1].Stale && !expired[2].Stale &&
            expired[2].Total == 2m && !expired[3].Total.HasValue && !expired[3].Stale &&
            !expired.Any(r => r.Best), "Stale, missing and fixed values must stay distinct");
        scan.Add("Regal Orb", 1.3m, "poe.ninja", shortLife);
        var fallback = scan.Evaluate();
        Check(fallback[0].Stale && !fallback[0].Best && fallback[1].Best && fallback[1].Total == 3.9m &&
            !fallback[1].Stale && fallback[1].CheckedUtc == now, "Rank fresh alternatives only");
        Check(ExpeditionPricing.Expire(fallback, now.AddSeconds(36)) && !fallback.Any(r => r.Best) &&
            !ExpeditionPricing.Expire(fallback, now.AddSeconds(37)), "Overlay must age out without another scan");
        scan.Add("Glassblower's Bauble", 3m, "poe.ninja", fresh);
        scan.Add("Glassblower's Bauble", 200m, "POE2 Scout", fresh.FailedRefresh());
        var updated = scan.Evaluate();
        Check(updated[0].Best && updated[0].Total == 6m && updated[0].Source == "poe.ninja" &&
            !updated[0].Stale, "Fresh recovery should replace stale values and resist a failed source");
        Check(ExpeditionPricing.ExchangeCategory("Uhtred's Sidereus") == "Runes" &&
            ExpeditionPricing.ExchangeCategory("Trickster's Shard") == "LineageSupportGems", "Named exchange fallback");
        Rectangle rect;
        using (var overlay = ExpeditionOverlay.Render(new Size(1920, 1080), expired, out rect))
        {
            int amber = 0;
            for (int y = 0; y < overlay.Height; ++y)
                for (int x = 0; x < overlay.Width; ++x)
                {
                    Color color = overlay.GetPixel(x, y);
                    if (color.R == 255 && color.G == 180 && color.B == 65)
                        ++amber;
                }
            Check(amber > 40, "Stale badge missing");
        }
    }

    // This mode runs separately so the WinForms message pump and the
    // process-local HTTP stand-in have no effect on the OCR tests.
    private sealed class OfflineRequests : IWebRequestCreate
    {
        public int Calls;
        public readonly ManualResetEvent Resume = new ManualResetEvent(false);

        public WebRequest Create(Uri uri)
        {
            Interlocked.Increment(ref Calls);
            Resume.WaitOne(5000);
            throw new IOException("Simulated offline request");
        }
    }

    private static void PumpUntil(Func<bool> ready)
    {
        for (int i = 0; i < 200 && !ready(); i++)
        {
            Forms.Application.DoEvents();
            Thread.Sleep(10);
        }
        Check(ready(), "Expected UI event did not occur");
    }

    private static void IdleChecks()
    {
        var offline = new OfflineRequests();
        Check(WebRequest.RegisterPrefix("https://", offline) && WebRequest.RegisterPrefix("http://", offline),
            "Cannot intercept test requests");
        using (var desk = new DeskWindow(ShopSettings.CreateDefault(), delegate { return true; }))
        {
            desk.Opacity = 0;
            desk.ShowInTaskbar = false;
            desk.Show();
            var favorites = desk.Favorites;
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            Check(!typeof(PriceFavoritesPanel).GetFields(fields).Any(f => f.FieldType == typeof(Forms.Timer)),
                "Favorites has an automatic timer");
            desk.SelectTab(DeskTab.Favorites);
            favorites.League = "Test league";
            desk.Hide();
            desk.Show();
            Forms.Application.DoEvents();
            var field = typeof(PriceFavoritesPanel).GetField("lookup", fields);
            Check(offline.Calls == 0 && field.GetValue(favorites) == null, "Unrequested market activity");
            var refresh = (Forms.Button)typeof(PriceFavoritesPanel).GetField("refreshAll", fields).GetValue(favorites);
            Action[] dismissals = {
                () => desk.SelectTab(DeskTab.Expedition),
                () => desk.WindowState = Forms.FormWindowState.Minimized,
                () => desk.Hide(),
                () => typeof(Forms.Form).GetMethod("OnDeactivate", fields).Invoke(desk, new object[] { EventArgs.Empty })
            };
            foreach (var leave in dismissals)
            {
                desk.Show();
                desk.WindowState = Forms.FormWindowState.Normal;
                desk.SelectTab(DeskTab.Favorites);
                Forms.Application.DoEvents();
                int before = offline.Calls;
                offline.Resume.Reset();
                // This test pumps messages itself instead of running Application.Run.
                // Give async continuations the same UI context as the desktop app.
                SynchronizationContext.SetSynchronizationContext(new Forms.WindowsFormsSynchronizationContext());
                refresh.PerformClick();
                PumpUntil(() => offline.Calls > before);
                var pending = (CancellationTokenSource)field.GetValue(favorites);
                leave();
                PumpUntil(() => pending.IsCancellationRequested);
                offline.Resume.Set();
                PumpUntil(() => field.GetValue(favorites) == null && refresh.Enabled);
                Check(offline.Calls == before + 1, "Cancelled lookup sent extra requests");
            }
        }
        offline.Resume.Dispose();
        Console.WriteLine("PASS  No idle lookups. Tab, minimize, hide and focus loss cancel pending requests.");
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 1 && args[0] == "--idle")
            {
                IdleChecks();
                return 0;
            }
            var defaults = new ShopSettings();
            var xml = new XmlSerializer(typeof(ShopSettings));
            using (var input = new StringReader("<ShopSettings><League>First</League></ShopSettings>"))
                defaults = (ShopSettings)xml.Deserialize(input);
            Check(defaults.ExpeditionF6 && defaults.ExpeditionTradeGems && defaults.ExpeditionPrices.Count == 0,
                "Legacy settings");
            var items = new[] {
                new MarketItem { Text = "Regal Orb", CurrentPrice = 2 },
                new MarketItem { Text = "Exalted Orb", CurrentPrice = 2 },
                new MarketItem { Text = "Glassblower's Bauble", CurrentPrice = 6.2 },
                new MarketItem { Text = "Uncut Skill Gem (Level 20)", CurrentPrice = 940 },
                new MarketItem { Text = "Uncut Support Gem (Level 5)", CurrentPrice = 36 },
                new MarketItem { Text = "Uhtred's Sidereus", CurrentPrice = 16 },
                new MarketItem { Text = "Perfect Flux", CurrentPrice = 58 },
                new MarketItem { Text = "Rakiata's Flow", CurrentPrice = 190 }
            };
            var capture = new ExpeditionPricing("First", Rows("2× Glassblower’s Bauble", "3x Regal Orb", "2x Exalted Orb"));
            DateTime now = DateTime.UtcNow;
            var fresh = MarketStamp.Read(new NameValueCollection { { "Date", now.ToString("R") } }, now);
            CheckFreshness(now, fresh, items);
            TradeLimitsTest.Run();
            RewardBadges();
            PageVisibility();
            RuneshapeMarketTest.Run();
            CheckListingQueue(fresh);
            CheckRuneshapes(fresh);
            capture.AddScout(items, fresh);
            var result = capture.Evaluate();
            Check(result[0].Best && result.Count(r => r.Best) == 1 && result[0].Total == 6.2m &&
                result[1].Total == 3 && result[2].Total == 2, "Stack totals or base conversion");
            var gems = new ExpeditionPricing("First", Rows("Support: Runic Infusion", "Skill Level 20: Skyfall",
                "Level 5: Uncut Support Gem", "Uncut Support Gem", "Support: Rakiata’s Flow", "lx Uhtred's Sidereus",
                "Perfect Flux x3", "Unknown", "", "Uncut Support Gem (Level 4)", "Random Currency"));
            gems.AddScout(items, fresh);
            defaults.ExpeditionPrices.Add(new ExpeditionPrice { League = "Other", Name = "Runic Infusion", Exalted = 500 });
            var quotes = gems.Evaluate();
            Check(!quotes[0].Total.HasValue && !quotes[1].Total.HasValue && quotes[1].Name == "Skyfall (Level 20)",
                "A named gem must not inherit a different league or a generic skill price");
            Check(quotes[2].Total == 18 && !quotes[3].Total.HasValue && quotes[4].Best && quotes[4].Total == 95,
                "Support matching");
            Check(quotes[5].Total == 8 && quotes[6].Total == 87 && quotes.Skip(7).All(q => !q.Total.HasValue),
                "Runes, multipliers, unknown values");
            defaults.ExpeditionPrices.Add(new ExpeditionPrice { League = "First", Name = "Runic Infusion", Exalted = 95 });
            defaults.ExpeditionF6 = false;
            defaults.ExpeditionTradeGems = false;
            using (var stream = new MemoryStream())
            {
                xml.Serialize(stream, defaults);
                stream.Position = 0;
                defaults = (ShopSettings)xml.Deserialize(stream);
            }
            gems.Add("Unknown", 95m, "poe.ninja", fresh);
            quotes = gems.Evaluate();
            Check(!defaults.ExpeditionF6 && !defaults.ExpeditionTradeGems && defaults.ExpeditionPrices.Count == 2 && !quotes[0].Total.HasValue &&
                !quotes[0].Best && quotes[4].Best && quotes[7].Best, "Ignore legacy overrides and rank fresh ties");
            var partial = new ExpeditionPricing("First", Rows("Exalted Orb", "Undiscovered")).Evaluate();
            Check(!partial.Any(r => r.Best), "Do not declare one priced option the winner by default.");
            Rectangle bounds;
            using (var overlay = ExpeditionOverlay.Render(new Size(1920, 1080), result, out bounds))
            {
                Check(bounds.Width > 620 && bounds.Left < 39 && bounds.Top < 118 && overlay.GetPixel(0, 0).A == 0,
                    "Overlay position and transparency");
            }
            if (args.Length == 2 && (args[0] == "--scrolled" || args[0] == "--wrapped" || args[0] == "--runeshapes"))
            {
                using (var image = new Bitmap(args[1])) CheckRewardImage(image, args[0], fresh);
            }
            else if (args.Length > 0)
            {
                using (var image = new Bitmap(args[0]))
                {
                    var rows = ExpeditionReader.ReadAsync(image).GetAwaiter().GetResult();
                    var names = rows.Select(r => r.Text).ToArray();
                    foreach (var name in names) Console.WriteLine(name);
                    if (args.Length > 1)
                        Check(names.SequenceEqual(args.Skip(1)), "OCR labels differ from expected values.");
                }
            }
            Console.WriteLine("PASS");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
