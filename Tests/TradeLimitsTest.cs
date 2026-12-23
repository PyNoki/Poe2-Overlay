using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;

internal static class TradeLimitsTest
{
    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Trade limits: " + detail);
    }

    private static void CheckLocalWindow(DateTime start, bool search, int capacity, int seconds, int spacing)
    {
        var gate = new TradeLimits();
        string label = (search ? "search " : "fetch ") + seconds + "s";
        for (int i = 0; i < capacity; i++)
        {
            var now = start.AddSeconds(i * spacing);
            Check(gate.Wait(search, now) == TimeSpan.Zero, label + " under budget");
            gate.Start(search, now);
            gate.Observe(search, null, 200, now);
        }
        Check(gate.Wait(search, start.AddSeconds(seconds - 1)).TotalSeconds >= 1, label + " ceiling");
        Check(gate.Wait(search, start.AddSeconds(seconds + 1)) == TimeSpan.Zero, label + " release");
    }

    internal static void Run()
    {
        var start = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
        var gate = new TradeLimits();
        DateTime now = start;
        var sent = new List<DateTime>();
        // Advance a simulated clock with zero network latency. Include one
        // fetch after each search and echo the server's rolling counters.
        for (int i = 1; i <= 10; i++)
        {
            var delay = gate.Wait(true, now);
            Check(delay.TotalSeconds <= 32, "normal scan would stop waiting for searches");
            now += delay;
            Check(gate.Wait(true, now) == TimeSpan.Zero, "search should fit after wait");
            gate.Start(true, now);
            sent.Add(now);
            int ten = sent.FindAll(t => (now - t).TotalSeconds < 10).Count;
            int minute = sent.FindAll(t => (now - t).TotalSeconds < 60).Count;
            Check(ten <= 2 && minute <= 7, "search burst consumed browser headroom");
            gate.Observe(true, new NameValueCollection {
                { "X-Rate-Limit-Rules", "Ip" },
                { "X-Rate-Limit-Ip", "5:10:60,15:60:300,30:300:1800,600:21600:3600" },
                { "X-Rate-Limit-Ip-State", ten + ":10:0," + minute + ":60:0," + i + ":300:0," + i + ":21600:0" }
            }, 200, now);
            Check(gate.Wait(false, now) == TimeSpan.Zero, "independent fetch policy");
            gate.Start(false, now);
            gate.Observe(false, null, 200, now);
            Check(gate.Wait(true, now) >= TimeSpan.FromMilliseconds(2200) &&
                gate.Wait(false, now) >= TimeSpan.FromMilliseconds(2200),
                "minimum spacing");
        }
        Check(sent[0] == start && sent[1] == start.AddMilliseconds(2200), "first pair of searches delayed");
        Check(sent[2] >= start.AddMilliseconds(10250), "third search ignored the short window");
        Check(sent[6] <= start.AddSeconds(32), "first seven searches too slow");
        Check(sent[7] >= start.AddMilliseconds(60250), "eighth search ignored the minute window");
        Check(sent[9] <= start.AddSeconds(72), "ten-gem scan took too long");

        CheckLocalWindow(start, true, 2, 10, 3);
        CheckLocalWindow(start, true, 7, 60, 8);
        CheckLocalWindow(start, true, 15, 300, 17);
        CheckLocalWindow(start, true, 300, 21600, 50);
        CheckLocalWindow(start, false, 25, 300, 10);
        CheckLocalWindow(start, false, 500, 21600, 30);

        gate = new TradeLimits();
        gate.Start(true, start);
        gate.Observe(true, new NameValueCollection {
            { "X-Rate-Limit-Rules", "Ip, Client" },
            { "X-Rate-Limit-Ip", "5:10:60, 15:60:300" },
            { "X-Rate-Limit-Ip-State", "2:10:0,6:60:0" },
            { "X-Rate-Limit-Client", "3:24:15" },
            { "X-Rate-Limit-Client-State", "2:24:0" }
        }, 200, start);
        Check(gate.Wait(true, start).TotalSeconds >= 24, "strictest active policy");
        Check(gate.Wait(true, start.AddSeconds(25)) == TimeSpan.Zero, "shared headroom released");
        gate.Start(true, start.AddSeconds(25));
        gate.Observe(true, new NameValueCollection {
            { "X-Rate-Limit-Ip", "malformed,30:300:1800" },
            { "X-Rate-Limit-Ip-State", "15:300:0" }
        }, 200, start.AddSeconds(25));
        Check(gate.Wait(true, start.AddSeconds(30)).TotalSeconds >= 270, "shared five-minute pressure");

        gate = new TradeLimits();
        gate.Start(false, start);
        gate.Observe(false, new NameValueCollection {
            { "X-Rate-Limit-Ip", "1:14:5,2:25:30" },
            { "X-Rate-Limit-Ip-State", "1:14:0,1:25:0" }
        }, 200, start);
        Check(gate.Wait(false, start).TotalSeconds >= 25, "two-call window reserves one for browser");
        Check(gate.Wait(false, start.AddSeconds(26)) == TimeSpan.Zero, "single-call window stays usable");

        gate = new TradeLimits();
        gate.Observe(true, new NameValueCollection { { "Retry-After", "75" } }, 429, start);
        Check(gate.Wait(false, start).TotalSeconds >= 75, "global cooldown");
        gate.Observe(false, new NameValueCollection {
            { "Retry-After", start.AddSeconds(120).ToString("R", CultureInfo.InvariantCulture) }
        }, 503, start);
        Check(gate.Wait(true, start).TotalSeconds >= 120, "HTTP date cooldown");
        gate.Observe(false, new NameValueCollection { { "X-Rate-Limit-Ip-State", "16:12:300" } }, 429, start);
        Check(gate.Wait(true, start).TotalSeconds >= 300, "longer server penalty");
        Check(gate.Wait(false, start.AddSeconds(302)) == TimeSpan.Zero, "cooldown elapsed");
        gate.Observe(true, null, 429, start.AddSeconds(305));
        Check(gate.Wait(false, start.AddSeconds(305)).TotalSeconds >= 60, "missing retry header");
    }
}
