using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;

// One instance per desktop session. The caller serializes requests, including
// cancellation and retries. All timestamps are UTC and supplied by the caller.
internal sealed class TradeLimits
{
    private sealed class Window
    {
        internal int Capacity, Seconds, Other;
        internal DateTime OtherUntil;
    }

    private sealed class Policy
    {
        internal readonly List<DateTime> Sent = new List<DateTime>();
        internal readonly Dictionary<string, Window> Windows =
            new Dictionary<string, Window>(StringComparer.OrdinalIgnoreCase);
        internal readonly int Spacing;
        internal int HistorySeconds = 21600;
        internal DateTime LastStart;

        internal Policy(int spacing, string defaults)
        {
            Spacing = spacing;
            Define("local", defaults);
        }

        internal void Define(string rule, string limits)
        {
            foreach (var entry in Entries(limits))
            {
                int count = entry[0], seconds = entry[1];
                if (count < 1) continue;
                string key = rule + ":" + seconds;
                Window window;
                if (!Windows.TryGetValue(key, out window))
                    Windows[key] = window = new Window { Seconds = seconds };
                // Stop at half of each shared window, including observed
                // traffic from other clients. A one-call window stays usable.
                window.Capacity = Math.Max(1, count / 2);
                HistorySeconds = Math.Max(HistorySeconds, seconds);
            }
        }
    }

    // Keep local ceilings even without headers. Spread the first seven
    // searches over 43s so the next window opens within the queue's 20s wait.
    private readonly Policy searches = new Policy(7200, "5:10:60,15:60:300,30:300:1800,600:21600:3600");
    private readonly Policy fetches = new Policy(2200, "12:4:10,16:12:300,50:300:300,1000:21600:1800");
    private DateTime blockedUntil;

    internal TimeSpan Wait(bool search, DateTime now)
    {
        var policy = search ? searches : fetches;
        var sent = policy.Sent;
        DateTime next = sent.Count == 0 ? blockedUntil :
            Later(blockedUntil, policy.LastStart.AddMilliseconds(policy.Spacing));
        foreach (Window window in policy.Windows.Values)
        {
            // The timestamp of the Nth most recent request determines when
            // another fits within a sliding window. Allow for clock rounding.
            int index = sent.Count - window.Capacity;
            double span = window.Seconds + .25;
            if (index >= 0) next = Later(next, sent[index].AddSeconds(span));
            if (window.Other == 0 || now >= window.OtherUntil) continue;
            int room = window.Capacity - window.Other;
            if (room > sent.Count) continue;
            DateTime release = window.OtherUntil;
            if (room > 0)
            {
                var local = sent[sent.Count - room].AddSeconds(span);
                if (local < release) release = local;
            }
            next = Later(next, release);
        }
        return next > now ? next - now : TimeSpan.Zero;
    }

    internal void Start(bool search, DateTime now)
    {
        var policy = search ? searches : fetches;
        policy.Sent.RemoveAll(t => (now - t).TotalSeconds > policy.HistorySeconds + 1.0);
        policy.LastStart = now;
        policy.Sent.Add(now);
    }

    internal void Observe(bool search, NameValueCollection headers, int httpStatus, DateTime now)
    {
        var policy = search ? searches : fetches;
        if (headers == null) headers = new NameValueCollection();
        // Use receipt time as a conservative bound on when the server counted
        // this request. A request lost in transit still counts from Start.
        if (policy.Sent.Count > 0)
            policy.Sent[policy.Sent.Count - 1] = now;

        foreach (string raw in (headers["X-Rate-Limit-Rules"] ?? "Ip").Split(','))
        {
            string rule = raw.Trim();
            if (rule.Length == 0) continue;
            string prefix = "X-Rate-Limit-" + rule;
            policy.Define(rule, headers[prefix]);
            foreach (var state in Entries(headers[prefix + "-State"]))
            {
                int used = state[0], seconds = state[1], timeout = state[2];
                if (timeout > 0) blockedUntil = Later(blockedUntil, now.AddSeconds(timeout + 1.0));
                Window window;
                if (!policy.Windows.TryGetValue(rule + ":" + seconds, out window) &&
                    !policy.Windows.TryGetValue("local:" + seconds, out window)) continue;
                // State includes our own calls. Unknown timestamps from other
                // tools count for one full window, or until updated by the server.
                int own = 0;
                for (int i = policy.Sent.Count - 1; i >= 0 && (now - policy.Sent[i]).TotalSeconds < seconds; i--)
                    own++;
                window.Other = Math.Max(0, used - own);
                window.OtherUntil = now.AddSeconds(seconds + .25);
            }
        }

        string retry = headers["Retry-After"];
        int delay;
        DateTime date;
        if (Int32.TryParse(retry, out delay) && delay > 0)
            blockedUntil = Later(blockedUntil, now.AddSeconds(delay + 1.0));
        else if (DateTime.TryParse(retry, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out date) && date > now)
            blockedUntil = Later(blockedUntil, date.AddSeconds(1));
        else if (httpStatus == 429)
            blockedUntil = Later(blockedUntil, now.AddMinutes(1));
    }

    private static DateTime Later(DateTime a, DateTime b) { return a > b ? a : b; }

    private static IEnumerable<int[]> Entries(string header)
    {
        if (String.IsNullOrWhiteSpace(header)) yield break;
        foreach (string value in header.Split(','))
        {
            var parts = value.Split(':');
            int count, seconds, penalty;
            if (parts.Length == 3 && Int32.TryParse(parts[0], out count) && count >= 0 &&
                Int32.TryParse(parts[1], out seconds) && seconds > 0 &&
                Int32.TryParse(parts[2], out penalty) && penalty >= 0)
                yield return new[] { count, seconds, penalty };
        }
    }
}
