using System;
using System.Collections.Specialized;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;

internal static class RuneshapeMarketTest
{
    private const string Exact = "Skill Level 20: Eternal March";
    private const string Any = "Skill: Eternal March";

    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Runeshape listings: " + detail);
    }

    private static ExpeditionPricing Scan(string league, params string[] labels)
    {
        return new ExpeditionPricing(league, labels.Select(label => new ExpeditionRow(Rectangle.Empty, label)).ToArray());
    }

    private static object Offer(string seller, int amount, int level = 20, string league = "A")
    {
        return new {
            item = new { baseType = "eternal MARCH", league, corrupted = false,
                properties = new[] { new { name = "Level", values = new[] { new object[] { level + " (Max)", 0 } } } } },
            listing = new { account = new { name = seller }, price = new { currency = "exalted", amount } }
        };
    }

    private static RuneshapeMarket.Reply Reply(object data)
    {
        return new RuneshapeMarket.Reply {
            Status = 200, Json = new JavaScriptSerializer().Serialize(data),
            Headers = new NameValueCollection { { "Age", "0" }, { "Cache-Control", "max-age=120" } }
        };
    }

    private static RuneshapeMarket.Reply Search(int count)
    {
        return Reply(new { id = "test", result = Enumerable.Range(1, count).Select(i => "id" + i).ToArray() });
    }

    private static void CheckFallback()
    {
        // Three matching listings but only two distinct sellers in the right league.
        var broad = new[] { Offer("other", 1, 20, "B"), Offer("low", 3, 19),
            Offer("first", 8), Offer("FIRST", 9), Offer("second", 10) };
        var exact = new[] { Offer("first", 8), Offer("second", 10), Offer("third", 12) };
        int searches = 0, fetches = 0;
        var market = new RuneshapeMarket((url, body, token) => {
            if (body == null) return Reply(new { result = ++fetches == 1 ? broad : exact });
            if (++searches == 1)
            {
                Check(!body.Contains("gem_level"), "expected broad search first");
                return Search(broad.Length);
            }
            Check(searches == 2 && body.Contains("gem_level") && body.Contains("\"min\":20") &&
                body.Contains("\"max\":20"), "insufficient sellers must trigger a level 20 search");
            return Search(exact.Length);
        });
        var scan = Scan("A", Exact, Any);
        var rows = scan.Evaluate();
        market.CheckAsync(scan, rows, delegate { }, CancellationToken.None).GetAwaiter().GetResult();
        Check(searches == 2 && fetches == 2 && rows[0].Total == 10m && rows[0].Sellers == 3 &&
            rows[1].Total == 8m && rows[1].Sellers == 3, "fallback mixed levels, sellers or leagues");
    }

    private static void BeforeSearch(RuneshapeMarket market, ExpeditionPricing scan, Action<ExpeditionResult[]> inspect)
    {
        var rows = scan.Evaluate();
        using (var cancel = new CancellationTokenSource())
        {
            try
            {
                market.CheckAsync(scan, rows, status => {
                    if (status == null || !status.StartsWith("Searching")) return;
                    inspect(rows);
                    cancel.Cancel();
                }, cancel.Token).GetAwaiter().GetResult();
                Check(false, "expected an uncached search to be cancelled");
            }
            catch (OperationCanceledException)
            {
                Check(cancel.IsCancellationRequested, "unexpected cancellation");
            }
        }
    }

    internal static void Run()
    {
        var offers = new[] { Offer("other", 1, 20, "B"), Offer("low", 2, 19), Offer("lower", 3, 18),
            Offer("first", 8), Offer("second", 10), Offer("third", 12) };
        int searches = 0, fetches = 0;
        var market = new RuneshapeMarket((url, body, token) => {
            if (body == null)
            {
                Check(++fetches == 1, "unexpected second fetch");
                return Reply(new { result = offers });
            }
            Check(++searches == 1 && body.Contains("Eternal March") && !body.Contains("gem_level"),
                "expected one all-level search even with the exact row first");
            return Search(offers.Length);
        });
        var scan = Scan("A", Exact, Any);
        var rows = scan.Evaluate();
        market.CheckAsync(scan, rows, delegate { }, CancellationToken.None).GetAwaiter().GetResult();
        Check(searches == 1 && fetches == 1 && rows[0].Total == 10m && rows[0].Sellers == 3 &&
            rows[1].Total == 3m && rows[1].Sellers == 5, "shared page must yield independent estimates");
        Check(rows[0].Best && !rows[1].Best && ExpeditionPricing.Expire(rows, DateTime.UtcNow.AddMinutes(3)) &&
            rows.All(r => r.Stale && !r.Best), "shared estimates outlived their provider expiry");

        // Exercise the independent fallback while the first market's spacing window elapses.
        CheckFallback();
        BeforeSearch(market, Scan("A", "Skill: Repulsion", Exact, Any), cached =>
            Check(!cached[0].Total.HasValue && cached[1].Total == 10m && cached[2].Total == 3m &&
                cached[1].CheckedUtc == rows[0].CheckedUtc && cached[2].ExpiresUtc == rows[1].ExpiresUtc,
                "later cache hits were hidden or renewed while starting an uncached search"));
        BeforeSearch(market, Scan("B", Exact, Any), other =>
            Check(other.All(r => !r.Total.HasValue), "cached prices crossed leagues"));
        Check(searches == 1 && fetches == 1, "request sent after cancellation");
    }
}
